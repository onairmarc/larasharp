using System.Collections.Frozen;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace LaraSharp.Auth.RBAC.Database;

internal sealed class EfRBACStore<TUser>(DbContext database, IHttpContextAccessor http) : IRBACStore<TUser> where TUser : Authenticatable
{
    private readonly Dictionary<(long User, long Team), RBACGrants> _grants = [];

    public async Task<RBACGrants> GetAsync(long userId, long? teamId)
    {
        var scope = Scope(teamId);
        var cache = http.HttpContext is not null && database.Database.CurrentTransaction is null && System.Transactions.Transaction.Current is null;
        if (cache && _grants.TryGetValue((userId, scope), out var cached))
        {
            return cached;
        }

        var roles = UserRoles(userId, scope);
        var inherited = database.Set<RolePermission>().Where(grant => roles.Any(link => link.RoleId == grant.RoleId));
        var grants = await roles.Select(link => new { IsRole = true, link.Role.Name })
            .Concat(UserPermissions(userId, scope).Select(link => new { IsRole = false, link.Permission.Name }))
            .Concat(inherited.Select(link => new { IsRole = false, link.Permission.Name }))
            .ToListAsync();

        var result = new RBACGrants(
            grants.Where(grant => grant.IsRole).Select(grant => grant.Name).ToFrozenSet(StringComparer.Ordinal),
            grants.Where(grant => !grant.IsRole).Select(grant => grant.Name).ToFrozenSet(StringComparer.Ordinal));
        if (cache)
        {
            _grants[(userId, scope)] = result;
        }

        return result;
    }

    public async Task ChangeRolesAsync(long userId, long? teamId, IReadOnlyCollection<string> names, RBACChange change)
    {
        var scope = Scope(teamId);
        var requested = RequestedNames(names);
        var current = await UserRoles(userId, scope).AsTracking()
            .Where(link => change == RBACChange.Sync || EF.Constant(requested).Contains(link.Role.Name))
            .Select(link => new { Link = link, link.Role.Name })
            .ToDictionaryAsync(row => row.Name, row => row.Link, StringComparer.Ordinal);

        await ReconcileAsync(current, requested, change, ResolveRolesAsync,
            role => new UserRole { UserId = userId, TeamId = scope, Role = role });
    }

    public async Task ChangePermissionsAsync(long userId, long? teamId, IReadOnlyCollection<string> names, RBACChange change)
    {
        var scope = Scope(teamId);
        var requested = RequestedNames(names);
        var current = await UserPermissions(userId, scope).AsTracking()
            .Where(link => change == RBACChange.Sync || EF.Constant(requested).Contains(link.Permission.Name))
            .Select(link => new { Link = link, link.Permission.Name })
            .ToDictionaryAsync(row => row.Name, row => row.Link, StringComparer.Ordinal);

        await ReconcileAsync(current, requested, change, ResolvePermissionsAsync,
            permission => new UserPermission { UserId = userId, TeamId = scope, Permission = permission });
    }

    public async Task ChangeRolePermissionsAsync(string role, IReadOnlyCollection<string> names, RBACChange change)
    {
        ValidateName(role);
        var roles = await FindRolesAsync([role]);
        var owner = roles.GetValueOrDefault(role);
        if (owner is null && (change == RBACChange.Remove || names.Count == 0))
        {
            return;
        }

        var requested = RequestedNames(names);
        var current = owner is null
            ? new Dictionary<string, RolePermission>(StringComparer.Ordinal)
            : await database.Set<RolePermission>().AsTracking()
                .Where(link => link.RoleId == owner.Id)
                .Where(link => change == RBACChange.Sync || EF.Constant(requested).Contains(link.Permission.Name))
                .Select(link => new { Link = link, link.Permission.Name })
                .ToDictionaryAsync(row => row.Name, row => row.Link, StringComparer.Ordinal);

        owner ??= new Role { Name = role };
        await ReconcileAsync(current, requested, change, ResolvePermissionsAsync,
            permission => new RolePermission { Role = owner, Permission = permission });
    }

    private IQueryable<UserRole> UserRoles(long userId, long scope)
        => database.Set<UserRole>().Where(link => link.UserId == userId && link.TeamId == scope);

    private IQueryable<UserPermission> UserPermissions(long userId, long scope)
        => database.Set<UserPermission>().Where(link => link.UserId == userId && link.TeamId == scope);

    private Task<Dictionary<string, Role>> FindRolesAsync(string[] names)
        => database.Set<Role>().AsTracking().Where(role => EF.Constant(names).Contains(role.Name))
            .ToDictionaryAsync(role => role.Name, StringComparer.Ordinal);

    private async Task<IEnumerable<Role>> ResolveRolesAsync(string[] names)
    {
        var roles = await FindRolesAsync(names);
        return names.Select(name => roles.GetValueOrDefault(name) ?? new Role { Name = name });
    }

    private async Task<IEnumerable<Permission>> ResolvePermissionsAsync(string[] names)
    {
        var permissions = await database.Set<Permission>().AsTracking().Where(permission => EF.Constant(names).Contains(permission.Name))
            .ToDictionaryAsync(permission => permission.Name, StringComparer.Ordinal);
        return names.Select(name => permissions.GetValueOrDefault(name) ?? new Permission { Name = name });
    }

    private static HashSet<string> RequestedNames(IReadOnlyCollection<string> names)
    {
        var requested = names.ToHashSet(StringComparer.Ordinal);
        foreach (var name in requested)
        {
            ValidateName(name);
        }

        return requested;
    }

    private static (string[] Additions, TLink[] Removals) GetChanges<TLink>(
        Dictionary<string, TLink> current, HashSet<string> requested, RBACChange change)
    {
        string[] MissingNames() => requested.Where(name => !current.ContainsKey(name)).ToArray();

        return change switch
        {
            RBACChange.Add => (MissingNames(), []),
            RBACChange.Remove => ([], current.Where(pair => requested.Contains(pair.Key)).Select(pair => pair.Value).ToArray()),
            RBACChange.Sync => (MissingNames(), current.Where(pair => !requested.Contains(pair.Key)).Select(pair => pair.Value).ToArray()),
            _ => throw new ArgumentOutOfRangeException(nameof(change))
        };
    }

    private async Task ReconcileAsync<TLink, TGrant>(
        Dictionary<string, TLink> current, HashSet<string> names, RBACChange change,
        Func<string[], Task<IEnumerable<TGrant>>> resolve, Func<TGrant, TLink> assign)
        where TLink : class
    {
        var (additions, removals) = GetChanges(current, names, change);
        if (additions.Length == 0 && removals.Length == 0)
        {
            return;
        }

        if (additions.Length > 0)
        {
            foreach (var grant in await resolve(additions))
            {
                database.Set<TLink>().Add(assign(grant));
            }
        }

        _grants.Clear();
        database.Set<TLink>().RemoveRange(removals);
        await database.SaveChangesAsync();
    }

    private static void ValidateName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, RBACModels.MaxNameLength, nameof(name));
    }

    private static long Scope(long? teamId)
    {
        // Nullable columns don't enforce uniqueness for global grants on SQLite or MySQL.
        if (teamId is null)
        {
            return 0;
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(teamId.Value, nameof(teamId));
        return teamId.Value;
    }
}

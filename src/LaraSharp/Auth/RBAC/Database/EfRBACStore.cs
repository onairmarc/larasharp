using System.Collections.Frozen;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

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
        await using var transaction = await BeginSyncAsync(change);
        UserRole Assign(Role role) => new() { UserId = userId, TeamId = scope, Role = role };
        if (change == RBACChange.Sync && database.Database.IsMySql())
        {
            await LockUserAsync(userId);
            await SyncAsync<UserRole, Role>(transaction, requested,
                $"SELECT * FROM role_user WHERE user_id = {userId} AND team_id = {scope} FOR UPDATE",
                link => link.RoleId, role => role.Id, ResolveRolesAsync, Assign);
            return;
        }

        var current = await UserRoles(userId, scope).AsTracking()
            .Where(link => change == RBACChange.Sync || EF.Constant(requested).Contains(link.Role.Name))
            .Select(link => new { Link = link, link.Role.Name })
            .ToDictionaryAsync(row => row.Name, row => row.Link, StringComparer.Ordinal);

        await ReconcileAsync(current, requested, change, ResolveRolesAsync, Assign, transaction);
    }

    public async Task ChangePermissionsAsync(long userId, long? teamId, IReadOnlyCollection<string> names, RBACChange change)
    {
        var scope = Scope(teamId);
        var requested = RequestedNames(names);
        await using var transaction = await BeginSyncAsync(change);
        UserPermission Assign(Permission permission) => new() { UserId = userId, TeamId = scope, Permission = permission };
        if (change == RBACChange.Sync && database.Database.IsMySql())
        {
            await LockUserAsync(userId);
            await SyncAsync<UserPermission, Permission>(transaction, requested,
                $"SELECT * FROM permission_user WHERE user_id = {userId} AND team_id = {scope} FOR UPDATE",
                link => link.PermissionId, permission => permission.Id, ResolvePermissionsAsync, Assign);
            return;
        }

        var current = await UserPermissions(userId, scope).AsTracking()
            .Where(link => change == RBACChange.Sync || EF.Constant(requested).Contains(link.Permission.Name))
            .Select(link => new { Link = link, link.Permission.Name })
            .ToDictionaryAsync(row => row.Name, row => row.Link, StringComparer.Ordinal);

        await ReconcileAsync(current, requested, change, ResolvePermissionsAsync, Assign, transaction);
    }

    public async Task ChangeRolePermissionsAsync(string role, IReadOnlyCollection<string> names, RBACChange change)
    {
        ValidateName(role);
        var requested = RequestedNames(names);
        await using var transaction = await BeginSyncAsync(change);
        if (change == RBACChange.Sync && database.Database.IsMySql())
        {
            var locked = await LockRoleAsync(role, requested.Count > 0);
            if (locked is not null)
            {
                await SyncAsync<RolePermission, Permission>(transaction, requested,
                    $"SELECT * FROM permission_role WHERE role_id = {locked.Id} FOR UPDATE",
                    link => link.PermissionId, permission => permission.Id, ResolvePermissionsAsync,
                    permission => new RolePermission { Role = locked, Permission = permission });
            }
            return;
        }

        var owner = (await FindRolesAsync([role])).GetValueOrDefault(role);
        if (owner is null && (change == RBACChange.Remove || requested.Count == 0))
        {
            return;
        }

        var current = owner is null
            ? new Dictionary<string, RolePermission>(StringComparer.Ordinal)
            : await database.Set<RolePermission>().AsTracking()
                .Where(link => link.RoleId == owner.Id)
                .Where(link => change == RBACChange.Sync || EF.Constant(requested).Contains(link.Permission.Name))
                .Select(link => new { Link = link, link.Permission.Name })
                .ToDictionaryAsync(row => row.Name, row => row.Link, StringComparer.Ordinal);

        owner ??= new Role { Name = role };
        await ReconcileAsync(current, requested, change, ResolvePermissionsAsync,
            permission => new RolePermission { Role = owner, Permission = permission }, transaction);
    }

    private async Task<IDbContextTransaction?> BeginSyncAsync(RBACChange change)
        => change == RBACChange.Sync && database.Database.CurrentTransaction is null && System.Transactions.Transaction.Current is null
            ? await database.Database.BeginTransactionAsync()
            : null;

    private Task LockUserAsync(long userId)
        => database.Database.ExecuteSqlAsync($"SELECT id FROM users WHERE id = {userId} FOR UPDATE");

    private async Task SyncAsync<TLink, TGrant>(IDbContextTransaction? transaction, HashSet<string> requested,
        FormattableString assignments, Func<TLink, long> linkId, Func<TGrant, long> grantId,
        Func<string[], bool, Task<IEnumerable<TGrant>>> resolve, Func<TGrant, TLink> assign) where TLink : class
    {
        // Locking reads see the latest committed rows even when the caller already has a repeatable-read snapshot.
        var links = database.Set<TLink>();
        var current = await links.FromSql(assignments).AsTracking().ToDictionaryAsync(linkId);
        var added = false;
        if (requested.Count > 0)
        {
            foreach (var grant in await resolve([.. requested], true))
            {
                if (!current.Remove(grantId(grant)))
                {
                    links.Add(assign(grant));
                    added = true;
                }
            }
        }

        if (added || current.Count > 0)
        {
            await SaveAsync(current.Values, transaction);
        }
    }

    private async Task<Role?> LockRoleAsync(string role, bool create)
    {
        if (create)
        {
            // A missing row can't serialize two creators. Acquire the unique name before reading assignments.
            var now = DateTime.UtcNow;
            await database.Database.ExecuteSqlAsync(
                $"INSERT INTO roles (name, created_at, updated_at) VALUES ({role}, {now}, {now}) ON DUPLICATE KEY UPDATE id = id");
        }

        var roles = await database.Set<Role>().FromSql($"SELECT * FROM roles WHERE name = {role} FOR UPDATE").AsTracking().ToListAsync();
        return roles.SingleOrDefault();
    }

    private IQueryable<UserRole> UserRoles(long userId, long scope)
        => database.Set<UserRole>().Where(link => link.UserId == userId && link.TeamId == scope);

    private IQueryable<UserPermission> UserPermissions(long userId, long scope)
        => database.Set<UserPermission>().Where(link => link.UserId == userId && link.TeamId == scope);

    private Task<Dictionary<string, Role>> FindRolesAsync(string[] names)
        => database.Set<Role>().AsTracking().Where(role => EF.Constant(names).Contains(role.Name))
            .ToDictionaryAsync(role => role.Name, StringComparer.Ordinal);

    private IQueryable<TGrant> LockCatalog<TGrant>(string[] names) where TGrant : class
    {
        var table = typeof(TGrant) == typeof(Role) ? "roles" : "permissions";
        var parameters = string.Join(", ", Enumerable.Range(0, names.Length).Select(index => $"{{{index}}}"));
        var sql = $"SELECT * FROM {table} WHERE name IN ({parameters}) LOCK IN SHARE MODE";
        return database.Set<TGrant>().FromSqlRaw(sql, names).AsTracking();
    }

    private async Task<IEnumerable<Role>> ResolveRolesAsync(string[] names, bool lockCatalog)
    {
        var roles = lockCatalog
            ? await LockCatalog<Role>(names).ToDictionaryAsync(role => role.Name, StringComparer.Ordinal)
            : await FindRolesAsync(names);
        return names.Select(name => roles.GetValueOrDefault(name) ?? new Role { Name = name });
    }

    private async Task<IEnumerable<Permission>> ResolvePermissionsAsync(string[] names, bool lockCatalog)
    {
        var query = lockCatalog ? LockCatalog<Permission>(names)
            : database.Set<Permission>().AsTracking().Where(permission => EF.Constant(names).Contains(permission.Name));
        var permissions = await query.ToDictionaryAsync(permission => permission.Name, StringComparer.Ordinal);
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

    private async Task ReconcileAsync<TLink, TGrant>(
        Dictionary<string, TLink> current, HashSet<string> requested, RBACChange change,
        Func<string[], bool, Task<IEnumerable<TGrant>>> resolve, Func<TGrant, TLink> assign, IDbContextTransaction? transaction)
        where TLink : class
    {
        var toRemove = change switch
        {
            RBACChange.Add => [],
            RBACChange.Remove => current.Where(pair => requested.Contains(pair.Key)),
            RBACChange.Sync => current.Where(pair => !requested.Contains(pair.Key)),
            _ => throw new ArgumentOutOfRangeException(nameof(change))
        };
        var removals = toRemove.Select(pair => pair.Value).ToArray();
        var additions = change == RBACChange.Remove
            ? []
            : requested.Where(name => !current.ContainsKey(name)).ToArray();

        if (additions.Length == 0 && removals.Length == 0)
        {
            return;
        }

        var links = database.Set<TLink>();
        if (additions.Length > 0)
        {
            foreach (var grant in await resolve(additions, false))
            {
                links.Add(assign(grant));
            }
        }

        await SaveAsync(removals, transaction);
    }

    private async Task SaveAsync<TLink>(IEnumerable<TLink> removals, IDbContextTransaction? transaction) where TLink : class
    {
        _grants.Clear();
        database.Set<TLink>().RemoveRange(removals);
        await database.SaveChangesAsync();
        if (transaction is not null)
        {
            await transaction.CommitAsync();
        }
    }

    private static void ValidateName(string name)
    {
        RBACNames.Validate(name);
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

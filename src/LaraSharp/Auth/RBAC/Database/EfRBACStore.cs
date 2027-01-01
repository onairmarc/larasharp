using System.Collections.Frozen;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LaraSharp.Auth.RBAC.Database;

internal sealed class EfRBACStore<TUser>(DbContext database, IHttpContextAccessor http) : IRBACStore<TUser> where TUser : Authenticatable
{
    private readonly Dictionary<(long User, long Team), RBACGrants> _grants = [];
    private bool InTransaction => database.Database.CurrentTransaction is not null || System.Transactions.Transaction.Current is not null;

    public async Task<RBACGrants> GetAsync(long userId, long? teamId)
    {
        var scope = Scope(teamId);
        var cache = http.HttpContext is not null && !InTransaction;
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
        await LockUserAsync(userId, change);
        var links = RequiresLock(change)
            ? database.Set<UserRole>().FromSql($"SELECT * FROM role_user WHERE user_id = {userId} AND team_id = {scope} FOR UPDATE")
            : UserRoles(userId, scope).Where(link => change == RBACChange.Sync || EF.Constant(requested).Contains(link.Role.Name));

        var current = await links.AsTracking().ToDictionaryAsync(link => link.RoleId);
        await ApplyAsync(transaction, change, current, requested, name => new Role { Name = name },
            role => new UserRole { UserId = userId, TeamId = scope, Role = role });
    }

    public async Task ChangePermissionsAsync(long userId, long? teamId, IReadOnlyCollection<string> names, RBACChange change)
    {
        var scope = Scope(teamId);
        var requested = RequestedNames(names);
        await using var transaction = await BeginSyncAsync(change);
        await LockUserAsync(userId, change);
        var links = RequiresLock(change)
            ? database.Set<UserPermission>().FromSql($"SELECT * FROM permission_user WHERE user_id = {userId} AND team_id = {scope} FOR UPDATE")
            : UserPermissions(userId, scope).Where(link => change == RBACChange.Sync || EF.Constant(requested).Contains(link.Permission.Name));

        var current = await links.AsTracking().ToDictionaryAsync(link => link.PermissionId);
        await ApplyAsync(transaction, change, current, requested, name => new Permission { Name = name },
            permission => new UserPermission { UserId = userId, TeamId = scope, Permission = permission });
    }

    public async Task ChangeRolePermissionsAsync(string role, IReadOnlyCollection<string> names, RBACChange change)
    {
        ValidateName(role);
        var requested = RequestedNames(names);
        await using var transaction = await BeginSyncAsync(change);
        var owner = RequiresLock(change)
            ? await LockRoleAsync(role, requested.Length > 0)
            : await database.Set<Role>().AsTracking().SingleOrDefaultAsync(item => item.Name == role);
        if (owner is null && (change == RBACChange.Remove || requested.Length == 0))
        {
            return;
        }

        var current = owner is null
            ? []
            : await RolePermissions(owner.Id, requested, change).AsTracking().ToDictionaryAsync(link => link.PermissionId);
        owner ??= new Role { Name = role };
        await ApplyAsync(transaction, change, current, requested, name => new Permission { Name = name },
            permission => new RolePermission { Role = owner, Permission = permission });
    }

    private bool RequiresLock(RBACChange change) => change == RBACChange.Sync && database.Database.IsMySql();

    private async Task<IDbContextTransaction?> BeginSyncAsync(RBACChange change)
        => change == RBACChange.Sync && !InTransaction
            ? await database.Database.BeginTransactionAsync()
            : null;

    private Task LockUserAsync(long userId, RBACChange change)
        => RequiresLock(change)
            ? database.Database.ExecuteSqlAsync($"SELECT id FROM users WHERE id = {userId} FOR UPDATE")
            : Task.CompletedTask;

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

    private IQueryable<RolePermission> RolePermissions(long roleId, string[] requested, RBACChange change)
        => RequiresLock(change)
            ? database.Set<RolePermission>().FromSql($"SELECT * FROM permission_role WHERE role_id = {roleId} FOR UPDATE")
            : database.Set<RolePermission>().Where(link => link.RoleId == roleId)
                .Where(link => change == RBACChange.Sync || EF.Constant(requested).Contains(link.Permission.Name));

    private IQueryable<TGrant> LockCatalog<TGrant>(string[] names) where TGrant : class
    {
        // Locking reads see current rows even if the caller already has a repeatable-read snapshot.
        var table = typeof(TGrant) == typeof(Role) ? "roles" : "permissions";
        var parameters = string.Join(", ", Enumerable.Range(0, names.Length).Select(index => $"{{{index}}}"));
        var sql = $"SELECT * FROM {table} WHERE name IN ({parameters}) LOCK IN SHARE MODE";
        return database.Set<TGrant>().FromSqlRaw(sql, names).AsTracking();
    }

    private async Task<IEnumerable<TGrant>> ResolveAsync<TGrant>(string[] names, RBACChange change, Func<string, TGrant> create)
        where TGrant : class, IRBACGrant
    {
        if (change == RBACChange.Remove || names.Length == 0)
        {
            return [];
        }

        var query = RequiresLock(change)
            ? LockCatalog<TGrant>(names)
            : database.Set<TGrant>().AsTracking().Where(grant => EF.Constant(names).Contains(grant.Name));
        var catalog = await query.ToDictionaryAsync(grant => grant.Name, StringComparer.Ordinal);
        return names.Select(name => catalog.GetValueOrDefault(name) ?? create(name));
    }

    private static string[] RequestedNames(IReadOnlyCollection<string> names)
    {
        var requested = names.Distinct(StringComparer.Ordinal).ToArray();
        foreach (var name in requested)
        {
            ValidateName(name);
        }

        return requested;
    }

    private async Task ApplyAsync<TLink, TGrant>(IDbContextTransaction? transaction, RBACChange change,
        Dictionary<long, TLink> current, string[] names, Func<string, TGrant> create, Func<TGrant, TLink> assign)
        where TLink : class
        where TGrant : class, IRBACGrant
    {
        if (!Enum.IsDefined(change))
        {
            throw new ArgumentOutOfRangeException(nameof(change));
        }

        if (change == RBACChange.Add && current.Count == names.Length)
        {
            return;
        }

        var requested = await ResolveAsync(names, change, create);
        var additions = new List<TLink>();
        foreach (var grant in requested)
        {
            if (!current.Remove(grant.Id))
            {
                additions.Add(assign(grant));
            }
        }

        if (additions.Count == 0 && current.Count == 0)
        {
            return;
        }

        _grants.Clear();
        var links = database.Set<TLink>();
        links.AddRange(additions);
        if (change != RBACChange.Add)
        {
            links.RemoveRange(current.Values);
        }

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

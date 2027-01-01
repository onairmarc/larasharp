using System.Collections.Frozen;
using LaraSharp.Auth.Database;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace LaraSharp.Auth.RBAC.Database;

internal sealed class EfRBACStore(DbContext database, IHttpContextAccessor http) : IRBACStore
{
    private readonly Dictionary<(PrincipalId Principal, long Team), RBACGrants> _grants = [];

    private bool InTransaction
        => database.Database.CurrentTransaction is not null || System.Transactions.Transaction.Current is not null;

    public async Task<RBACGrants> GetAsync(PrincipalId principal, long? teamId)
    {
        var scope = Scope(teamId);
        var cache = http.HttpContext is not null && !InTransaction;

        if (cache && _grants.TryGetValue((principal, scope), out var cached))
        {
            return cached;
        }

        var roles = principal.IsServiceAccount
            ? ServiceAccountRoles(principal.Id, scope).Select(link => link.Role)
            : UserRoles(principal.Id, scope).Select(link => link.Role);
        var inherited = database.Set<RolePermission>().Where(grant => roles.Any(role => role.Id == grant.RoleId));
        var grants = await roles.Select(role => new { IsRole = true, role.Name })
            .Concat(inherited.Select(link => new { IsRole = false, link.Permission.Name }))
            .ToListAsync();

        var result = new RBACGrants(
            grants.Where(grant => grant.IsRole).Select(grant => grant.Name).ToFrozenSet(StringComparer.Ordinal),
            grants.Where(grant => !grant.IsRole).Select(grant => grant.Name).ToFrozenSet(StringComparer.Ordinal));

        if (cache)
        {
            _grants[(principal, scope)] = result;
        }

        return result;
    }

    public async Task ChangeRolesAsync(PrincipalId principal, long? teamId, IReadOnlyCollection<string> names, RBACChange change)
    {
        var scope = Scope(teamId);
        await ApplyChangeAsync(change, names, request => UpdateRolesAsync(principal, scope, request));
    }

    public async Task ChangeRolePermissionsAsync(string role, IReadOnlyCollection<string> names, RBACChange change)
    {
        ValidateName(role);
        await ApplyChangeAsync(change, names, request => UpdatePermissionsAsync(role, request));
    }

    private async Task<bool> UpdateRolesAsync(PrincipalId principal, long scope, GrantChange request)
    {
        if (request.LockRows)
        {
            await LockPrincipalAsync(principal);
        }

        var requested = await ResolveAsync(request, name => new Role { Name = name });

        return principal.IsServiceAccount
            ? await AssignAsync(ServiceAccountRoles(principal.Id, scope, request.LockRows),
                role => new ServiceAccountRole { ServiceAccountId = principal.Id, TeamId = scope, Role = role })
            : await AssignAsync(UserRoles(principal.Id, scope, request.LockRows),
                role => new UserRole { UserId = principal.Id, TeamId = scope, Role = role });

        async Task<bool> AssignAsync<TLink>(IQueryable<TLink> links, Func<Role, TLink> assign) where TLink : AssignedRole
        {
            if (request.Operation == RBACChange.Add && request.LockRows)
            {
                var ids = requested.Select(role => role.Id).ToArray();
                links = links.Where(link => EF.Constant(ids).Contains(link.RoleId));
            }
            else if (request.Operation != RBACChange.Sync)
            {
                links = links.Where(link => EF.Constant(request.Names).Contains(link.Role.Name));
            }

            var current = await links.AsTracking().ToDictionaryAsync(link => link.RoleId);

            return Reconcile(request.Operation, current, requested, assign);
        }
    }

    private async Task<bool> UpdatePermissionsAsync(string role, GrantChange request)
    {
        var owner = request.LockRows
            ? await LockRoleAsync(role, request.CanCreate)
            : await database.Set<Role>().AsTracking().SingleOrDefaultAsync(item => item.Name == role);

        if (owner is null && !request.CanCreate)
        {
            return false;
        }

        var requested = await ResolveAsync(request, name => new Permission { Name = name });
        var current = owner is null
            ? []
            : await RolePermissions(owner.Id, request).AsTracking().ToDictionaryAsync(link => link.PermissionId);

        owner ??= new Role { Name = role };

        return Reconcile(request.Operation, current, requested,
            permission => new RolePermission { Role = owner, Permission = permission });
    }

    private Task LockPrincipalAsync(PrincipalId principal)
        => principal.IsServiceAccount
            ? database.Database.ExecuteSqlAsync($"SELECT id FROM service_accounts WHERE id = {principal.Id} FOR UPDATE")
            : database.Database.ExecuteSqlAsync($"SELECT id FROM users WHERE id = {principal.Id} FOR UPDATE");

    private async Task<Role?> LockRoleAsync(string role, bool create)
    {
        if (create)
        {
            await EnsureCatalogAsync<Role>([role]);
        }

        var roles = await database.Set<Role>().FromSql($"SELECT * FROM roles WHERE name = {role} FOR UPDATE").AsTracking().ToListAsync();

        return roles.SingleOrDefault();
    }

    private IQueryable<UserRole> UserRoles(long userId, long scope, bool lockRows = false)
        => lockRows
            ? database.Set<UserRole>().FromSql($"SELECT * FROM role_user WHERE user_id = {userId} AND team_id = {scope} FOR UPDATE")
            : database.Set<UserRole>().Where(link => link.UserId == userId && link.TeamId == scope);

    private IQueryable<ServiceAccountRole> ServiceAccountRoles(long accountId, long scope, bool lockRows = false)
        => lockRows
            ? database.Set<ServiceAccountRole>().FromSql($"SELECT * FROM role_service_account WHERE service_account_id = {accountId} AND team_id = {scope} FOR UPDATE")
            : database.Set<ServiceAccountRole>().Where(link => link.ServiceAccountId == accountId && link.TeamId == scope);

    private IQueryable<RolePermission> RolePermissions(long roleId, GrantChange request)
        => request.LockRows
            ? database.Set<RolePermission>().FromSql($"SELECT * FROM permission_role WHERE role_id = {roleId} FOR UPDATE")
            : database.Set<RolePermission>().Where(link => link.RoleId == roleId)
                .Where(link => request.Operation == RBACChange.Sync || EF.Constant(request.Names).Contains(link.Permission.Name));

    private Task EnsureCatalogAsync<TGrant>(string[] names) where TGrant : RBACGrant
    {
        // Acquire unique names in a stable order before locking assignment ranges. Shared gap locks can deadlock two creators.
        var table = typeof(TGrant) == typeof(Role) ? "roles" : "permissions";
        var values = string.Join(", ", Enumerable.Range(0, names.Length).Select(index => $"({{{index}}}, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6))"));
        var sql = $"INSERT INTO {table} (name, created_at, updated_at) VALUES {values} ON DUPLICATE KEY UPDATE id = id";

        return database.Database.ExecuteSqlRawAsync(sql, names.Order(StringComparer.Ordinal).ToArray());
    }

    private IQueryable<TGrant> LockCatalog<TGrant>(string[] names) where TGrant : class
    {
        // Locking reads see current rows even if the caller already has a repeatable-read snapshot.
        var table = typeof(TGrant) == typeof(Role) ? "roles" : "permissions";
        var parameters = string.Join(", ", Enumerable.Range(0, names.Length).Select(index => $"{{{index}}}"));
        var sql = $"SELECT * FROM {table} WHERE name IN ({parameters}) LOCK IN SHARE MODE";

        return database.Set<TGrant>().FromSqlRaw(sql, names).AsTracking();
    }

    private async Task<TGrant[]> ResolveAsync<TGrant>(GrantChange request, Func<string, TGrant> create)
        where TGrant : RBACGrant
    {
        if (!request.CanCreate)
        {
            return [];
        }

        if (request.LockRows)
        {
            await EnsureCatalogAsync<TGrant>(request.Names);

            return await LockCatalog<TGrant>(request.Names).ToArrayAsync();
        }

        var query = database.Set<TGrant>().AsTracking().Where(grant => EF.Constant(request.Names).Contains(grant.Name));
        var catalog = await query.ToDictionaryAsync(grant => grant.Name, StringComparer.Ordinal);

        return request.Names.Select(name => catalog.GetValueOrDefault(name) ?? create(name)).ToArray();
    }

    private sealed record GrantChange(RBACChange Operation, string[] Names, bool IsMySql)
    {
        internal bool CanCreate
            => Operation != RBACChange.Remove && Names.Length > 0;

        internal bool NeedsTransaction
            => Operation == RBACChange.Sync || LockRows;

        internal bool LockRows
            => IsMySql && (Operation == RBACChange.Sync || CanCreate);
    }

    private async Task ApplyChangeAsync(RBACChange change, IReadOnlyCollection<string> names, Func<GrantChange, Task<bool>> apply)
    {
        database.RequireCleanContext("modifying roles or permissions");
        if (!Enum.IsDefined(change))
        {
            throw new ArgumentOutOfRangeException(nameof(change));
        }

        var requested = names.Distinct(StringComparer.Ordinal).ToArray();

        foreach (var name in requested)
        {
            ValidateName(name);
        }

        var request = new GrantChange(change, requested, database.Database.IsMySql());
        var callerTransaction = InTransaction;
        var tracked = TrackedGrants().Select(entry => entry.Entity).ToHashSet(ReferenceEqualityComparer.Instance);
        var completed = false;

        try
        {
            await using var transaction = request.NeedsTransaction && !callerTransaction
                ? await database.Database.BeginTransactionAsync()
                : null;

            if (await apply(request))
            {
                _grants.Clear();
                await database.SaveChangesAsync();

                if (transaction is not null)
                {
                    await transaction.CommitAsync();
                }
            }

            completed = true;
        }
        finally
        {
            // EF accepts a save before the caller decides whether to commit or roll back.
            if (!completed || callerTransaction)
            {
                RestoreTracking(tracked);
            }
        }
    }

    private IEnumerable<EntityEntry> TrackedGrants()
        => database.ChangeTracker.Entries().Where(entry => entry.Entity is RBACGrant or AssignedRole or RolePermission);

    private void RestoreTracking(HashSet<object> tracked)
    {
        // Detach links before their principals to avoid cascading changes during cleanup.
        foreach (var entry in TrackedGrants().OrderBy(entry => entry.Entity is RBACGrant).ToArray())
        {
            if (!tracked.Contains(entry.Entity))
            {
                entry.State = EntityState.Detached;
            }
            else if (entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Unchanged;
            }
        }
    }

    private bool Reconcile<TLink, TGrant>(RBACChange change, Dictionary<long, TLink> current, TGrant[] requested, Func<TGrant, TLink> assign)
        where TLink : class
        where TGrant : RBACGrant
    {
        var changed = false;

        foreach (var grant in requested)
        {
            if (!current.Remove(grant.Id))
            {
                database.Add(assign(grant));
                changed = true;
            }
        }

        if (change != RBACChange.Add && current.Count > 0)
        {
            database.RemoveRange(current.Values);
            changed = true;
        }

        return changed;
    }

    private static void ValidateName(string name)
    {
        RBACNames.Validate(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, RBACGrant.MaxNameLength, nameof(name));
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

using System.Collections.Frozen;
using LaraSharp.Auth.Database;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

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
        using var request = PrepareChange(change, names);
        await using var ownedTransaction = await BeginChangeTransactionAsync(request);

        if (request.LockRows)
        {
            await LockPrincipalAsync(principal);
        }

        var requested = await ResolveAsync(request, name => new Role { Name = name });

        if (principal.IsServiceAccount)
        {
            await ApplyRolesAsync(ServiceAccountRoles(principal.Id, scope, request.LockRows),
                role => new ServiceAccountRole { ServiceAccountId = principal.Id, TeamId = scope, Role = role });
        }
        else
        {
            await ApplyRolesAsync(UserRoles(principal.Id, scope, request.LockRows),
                role => new UserRole { UserId = principal.Id, TeamId = scope, Role = role });
        }

        async Task ApplyRolesAsync<TLink>(IQueryable<TLink> links, Func<Role, TLink> assign) where TLink : AssignedRole
        {
            if (change == RBACChange.Add && request.LockRows)
            {
                var ids = requested.Select(role => role.Id).ToArray();
                links = links.Where(link => EF.Constant(ids).Contains(link.RoleId));
            }
            else if (change != RBACChange.Sync)
            {
                links = links.Where(link => EF.Constant(request.Names).Contains(link.Role.Name));
            }

            var current = await links.AsTracking().ToDictionaryAsync(link => link.RoleId);
            await ReconcileAsync(ownedTransaction, request, current, requested, assign);
        }
    }

    public async Task ChangeRolePermissionsAsync(string role, IReadOnlyCollection<string> names, RBACChange change)
    {
        ValidateName(role);
        using var request = PrepareChange(change, names);
        await using var ownedTransaction = await BeginChangeTransactionAsync(request);

        var owner = request.LockRows
            ? await LockRoleAsync(role, request.CanCreate)
            : await database.Set<Role>().AsTracking().SingleOrDefaultAsync(item => item.Name == role);

        if (owner is null && !request.CanCreate)
        {
            return;
        }

        var requested = await ResolveAsync(request, name => new Permission { Name = name });
        var current = owner is null
            ? []
            : await RolePermissions(owner.Id, request).AsTracking().ToDictionaryAsync(link => link.PermissionId);

        owner ??= new Role { Name = role };
        await ReconcileAsync(ownedTransaction, request, current, requested,
            permission => new RolePermission { Role = owner, Permission = permission });
    }

    private async Task<IDbContextTransaction?> BeginChangeTransactionAsync(GrantChange request)
        => request.NeedsTransaction && !InTransaction
            ? await database.Database.BeginTransactionAsync()
            : null;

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

    private sealed class GrantChange(DbContext database, RBACChange operation, string[] names) : IDisposable
    {
        private readonly HashSet<object> _tracked = database.ChangeTracker.Entries()
            .Where(entry => entry.Entity is RBACGrant or AssignedRole or RolePermission)
            .Select(entry => entry.Entity).ToHashSet(ReferenceEqualityComparer.Instance);

        internal RBACChange Operation { get; } = operation;
        internal string[] Names { get; } = names;
        internal bool KeepTracked { get; set; }

        internal bool CanCreate
            => Operation != RBACChange.Remove && Names.Length > 0;

        internal bool NeedsTransaction
            => Operation == RBACChange.Sync || LockRows;

        internal bool LockRows
            => (Operation == RBACChange.Sync || CanCreate) && database.Database.IsMySql();

        public void Dispose()
        {
            // EF accepts changes before a caller-owned transaction can roll back.
            if (KeepTracked)
            {
                return;
            }

            var entries = database.ChangeTracker.Entries()
                .Where(entry => entry.Entity is RBACGrant or AssignedRole or RolePermission)
                .OrderBy(entry => entry.Entity is RBACGrant).ToArray();

            foreach (var entry in entries)
            {
                if (!_tracked.Contains(entry.Entity))
                {
                    entry.State = EntityState.Detached;
                }
                else if (entry.State == EntityState.Deleted)
                {
                    entry.State = EntityState.Unchanged;
                }
            }
        }
    }

    private GrantChange PrepareChange(RBACChange change, IReadOnlyCollection<string> names)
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

        return new GrantChange(database, change, requested);
    }

    private async Task ReconcileAsync<TLink, TGrant>(IDbContextTransaction? ownedTransaction, GrantChange request,
        Dictionary<long, TLink> current, TGrant[] requested, Func<TGrant, TLink> assign)
        where TLink : class
        where TGrant : RBACGrant
    {
        var change = request.Operation;
        var additions = new List<TLink>();

        foreach (var grant in requested)
        {
            if (!current.Remove(grant.Id))
            {
                additions.Add(assign(grant));
            }
        }

        if (additions.Count == 0 && (current.Count == 0 || change == RBACChange.Add))
        {
            request.KeepTracked = !InTransaction || ownedTransaction is not null;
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

        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync();
        }

        request.KeepTracked = !InTransaction;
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

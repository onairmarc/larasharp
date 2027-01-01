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
        var request = PrepareChange(change, names);
        await using var ownedTransaction = await BeginSyncTransactionAsync(change);

        if (request.LockRows)
        {
            await LockPrincipalAsync(principal);
        }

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
            if (change != RBACChange.Sync)
            {
                links = links.Where(link => EF.Constant(request.Names).Contains(link.Role.Name));
            }

            var current = await links.AsTracking().ToDictionaryAsync(link => link.RoleId);
            await ReconcileAsync(ownedTransaction, request, current, name => new Role { Name = name }, assign);
        }
    }

    public async Task ChangeRolePermissionsAsync(string role, IReadOnlyCollection<string> names, RBACChange change)
    {
        ValidateName(role);
        var request = PrepareChange(change, names);
        await using var ownedTransaction = await BeginSyncTransactionAsync(change);

        var owner = request.LockRows
            ? await LockRoleAsync(role, request.CanCreate)
            : await database.Set<Role>().AsTracking().SingleOrDefaultAsync(item => item.Name == role);

        if (owner is null && !request.CanCreate)
        {
            return;
        }

        var current = owner is null
            ? []
            : await RolePermissions(owner.Id, request).AsTracking().ToDictionaryAsync(link => link.PermissionId);

        owner ??= new Role { Name = role };
        await ReconcileAsync(ownedTransaction, request, current, name => new Permission { Name = name },
            permission => new RolePermission { Role = owner, Permission = permission });
    }

    private async Task<IDbContextTransaction?> BeginSyncTransactionAsync(RBACChange change)
        => change == RBACChange.Sync && !InTransaction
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
            // A missing row can't serialize two creators. Acquire the unique name before reading assignments.
            var now = DateTime.UtcNow;
            await database.Database.ExecuteSqlAsync(
                $"INSERT INTO roles (name, created_at, updated_at) VALUES ({role}, {now}, {now}) ON DUPLICATE KEY UPDATE id = id");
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

    private IQueryable<TGrant> LockCatalog<TGrant>(string[] names) where TGrant : class
    {
        // Locking reads see current rows even if the caller already has a repeatable-read snapshot.
        var table = typeof(TGrant) == typeof(Role) ? "roles" : "permissions";
        var parameters = string.Join(", ", Enumerable.Range(0, names.Length).Select(index => $"{{{index}}}"));
        var sql = $"SELECT * FROM {table} WHERE name IN ({parameters}) LOCK IN SHARE MODE";

        return database.Set<TGrant>().FromSqlRaw(sql, names).AsTracking();
    }

    private async Task<IEnumerable<TGrant>> ResolveAsync<TGrant>(GrantChange request, Func<string, TGrant> create)
        where TGrant : RBACGrant
    {
        if (!request.CanCreate)
        {
            return [];
        }

        var query = request.LockRows
            ? LockCatalog<TGrant>(request.Names)
            : database.Set<TGrant>().AsTracking().Where(grant => EF.Constant(request.Names).Contains(grant.Name));
        var catalog = await query.ToDictionaryAsync(grant => grant.Name, StringComparer.Ordinal);

        return request.Names.Select(name => catalog.GetValueOrDefault(name) ?? create(name));
    }

    private readonly record struct GrantChange(RBACChange Operation, string[] Names, bool LockRows)
    {
        internal bool CanCreate
            => Operation != RBACChange.Remove && Names.Length > 0;
    }

    private GrantChange PrepareChange(RBACChange change, IReadOnlyCollection<string> names)
    {
        database.RequireCleanContext("modifying roles or permissions");
        var requested = names.Distinct(StringComparer.Ordinal).ToArray();

        foreach (var name in requested)
        {
            ValidateName(name);
        }

        return new GrantChange(change, requested, change == RBACChange.Sync && database.Database.IsMySql());
    }

    private async Task ReconcileAsync<TLink, TGrant>(IDbContextTransaction? ownedTransaction, GrantChange request,
        Dictionary<long, TLink> current, Func<string, TGrant> create, Func<TGrant, TLink> assign)
        where TLink : class
        where TGrant : RBACGrant
    {
        var change = request.Operation;

        if (!Enum.IsDefined(change))
        {
            throw new ArgumentOutOfRangeException(nameof(change));
        }

        if (change == RBACChange.Add && current.Count == request.Names.Length)
        {
            return;
        }

        var requested = await ResolveAsync(request, create);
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

        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync();
        }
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
namespace LaraSharp.Auth.RBAC;

internal sealed class RBAC<TUser>(
    IRBACStore<TUser> store,
    Func<long?> currentUser,
    ITenantProvider? tenant = null,
    long? teamId = null,
    bool missingTenant = false) : AccessChecks, IRBAC<TUser> where TUser : Authenticatable
{
    public IRBAC<TUser> ForTeam(long id)
    {
        RequireScope();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        if (teamId.HasValue && teamId != id)
        {
            throw new InvalidOperationException("The team ID conflicts with the selected RBAC scope.");
        }

        return new RBAC<TUser>(store, currentUser, tenant, id);
    }

    public IRBAC<TUser> ForCurrentTenant()
        => tenant?.TenantId is long id
            ? ForTeam(id)
            : new RBAC<TUser>(store, currentUser, missingTenant: true);

    public IUserAccess ForUser(TUser user) => new UserAccess(this, user.Id);

    public IPermissionAssignments ForRole(RoleName role)
    {
        RequireScope();
        if (teamId.HasValue)
        {
            throw new InvalidOperationException("Role permissions apply globally. Use the unscoped RBAC service.");
        }

        return new RoleAccess(store, role);
    }

    protected override Task<RBACGrants?> GrantsAsync() => GrantsAsync(currentUser());

    private async Task<RBACGrants?> GrantsAsync(long? userId)
        => !missingTenant && userId is > 0 ? await store.GetAsync(userId.Value, teamId) : null;

    private void RequireScope()
    {
        if (missingTenant)
        {
            throw new InvalidOperationException("RBAC requires a current tenant for this scope.");
        }
    }

    private static HashSet<string> Names(PermissionName[] permissions)
        => permissions.Select(permission => permission.Value).ToHashSet(StringComparer.Ordinal);

    private sealed class RoleAccess(IRBACStore<TUser> store, RoleName role) : IPermissionAssignments
    {
        public Task GivePermissionAsync(params PermissionName[] permissions)
            => store.ChangeRolePermissionsAsync(role.Value, Names(permissions), RBACChange.Add);

        public Task RemovePermissionAsync(params PermissionName[] permissions)
            => store.ChangeRolePermissionsAsync(role.Value, Names(permissions), RBACChange.Remove);

        public Task SyncPermissionsAsync(params PermissionName[] permissions)
            => store.ChangeRolePermissionsAsync(role.Value, Names(permissions), RBACChange.Sync);
    }

    private sealed class UserAccess(RBAC<TUser> scope, long userId) : AccessChecks, IUserAccess
    {
        protected override Task<RBACGrants?> GrantsAsync() => scope.GrantsAsync(userId);

        public Task AssignRoleAsync(params RoleName[] roles) => scope.ChangeRolesAsync(userId, roles, RBACChange.Add);
        public Task RemoveRoleAsync(params RoleName[] roles) => scope.ChangeRolesAsync(userId, roles, RBACChange.Remove);
        public Task SyncRolesAsync(params RoleName[] roles) => scope.ChangeRolesAsync(userId, roles, RBACChange.Sync);

        public Task GivePermissionAsync(params PermissionName[] permissions) => scope.ChangePermissionsAsync(userId, permissions, RBACChange.Add);
        public Task RemovePermissionAsync(params PermissionName[] permissions) => scope.ChangePermissionsAsync(userId, permissions, RBACChange.Remove);
        public Task SyncPermissionsAsync(params PermissionName[] permissions) => scope.ChangePermissionsAsync(userId, permissions, RBACChange.Sync);
    }

    private Task ChangeRolesAsync(long userId, RoleName[] roles, RBACChange change)
    {
        RequireScope();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        return store.ChangeRolesAsync(userId, teamId, roles.Select(role => role.Value).ToHashSet(StringComparer.Ordinal), change);
    }

    private Task ChangePermissionsAsync(long userId, PermissionName[] permissions, RBACChange change)
    {
        RequireScope();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        return store.ChangePermissionsAsync(userId, teamId, Names(permissions), change);
    }
}

internal abstract class AccessChecks : IAccess
{
    protected abstract Task<RBACGrants?> GrantsAsync();

    public async Task<bool> HasRoleAsync(RoleName role)
        => (await GrantsAsync())?.Roles.Contains(role.Value) == true;

    public async Task<bool> HasAnyRoleAsync(params RoleName[] roles)
        => await GrantsAsync() is { } grants && roles.Any(role => grants.Roles.Contains(role.Value));

    public async Task<bool> HasAllRolesAsync(params RoleName[] roles)
        => roles.Length > 0 && await GrantsAsync() is { } grants && roles.All(role => grants.Roles.Contains(role.Value));

    public async Task<bool> HasPermissionAsync(PermissionName permission)
        => (await GrantsAsync())?.Permissions.Contains(permission.Value) == true;

    public async Task<bool> HasAnyPermissionAsync(params PermissionName[] permissions)
        => await GrantsAsync() is { } grants && permissions.Any(permission => grants.Permissions.Contains(permission.Value));

    public async Task<bool> HasAllPermissionsAsync(params PermissionName[] permissions)
        => permissions.Length > 0 && await GrantsAsync() is { } grants && permissions.All(permission => grants.Permissions.Contains(permission.Value));
}

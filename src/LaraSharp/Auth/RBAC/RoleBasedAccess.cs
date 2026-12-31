namespace LaraSharp.Auth.RBAC;

internal sealed class RoleBasedAccess<TUser>(
    IRBACStore<TUser> store,
    Func<long?> currentUser,
    ITenantProvider? tenant = null) : AccessChecks, IRBAC<TUser> where TUser : Authenticatable
{
    private long? TeamId { get; init; }
    private bool MissingTenant { get; init; }

    public IRBAC<TUser> ForTeam(long id)
    {
        RequireScope();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        if (TeamId.HasValue && TeamId != id)
        {
            throw new InvalidOperationException("The team ID conflicts with the selected RBAC scope.");
        }

        return new RoleBasedAccess<TUser>(store, currentUser, tenant) { TeamId = id };
    }

    public IRBAC<TUser> ForCurrentTenant()
        => tenant?.TenantId is long id
            ? ForTeam(id)
            : new RoleBasedAccess<TUser>(store, currentUser) { MissingTenant = true };

    public IUserAccess ForUser(TUser user) => new UserAccess(this, user.Id);

    public IPermissionAssignments ForRole(RoleName role)
    {
        RequireScope();
        if (TeamId.HasValue)
        {
            throw new InvalidOperationException("Role permissions apply globally. Use the unscoped RBAC service.");
        }

        return new RoleAccess(store, role);
    }

    protected override Task<RBACGrants?> GrantsAsync() => GrantsAsync(currentUser());

    private async Task<RBACGrants?> GrantsAsync(long? userId)
    {
        if (MissingTenant || userId is not > 0)
        {
            return null;
        }

        return await store.GetAsync(userId.Value, TeamId);
    }

    private void RequireScope()
    {
        if (MissingTenant)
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

    private sealed class UserAccess(RoleBasedAccess<TUser> scope, long userId) : AccessChecks, IUserAccess
    {
        protected override Task<RBACGrants?> GrantsAsync() => scope.GrantsAsync(userId);

        public Task AssignRoleAsync(params RoleName[] roles) => scope.ChangeRolesAsync(userId, roles, RBACChange.Add);
        public Task RemoveRoleAsync(params RoleName[] roles) => scope.ChangeRolesAsync(userId, roles, RBACChange.Remove);
        public Task SyncRolesAsync(params RoleName[] roles) => scope.ChangeRolesAsync(userId, roles, RBACChange.Sync);

        public Task GivePermissionAsync(params PermissionName[] permissions) => scope.ChangePermissionsAsync(userId, permissions, RBACChange.Add);
        public Task RemovePermissionAsync(params PermissionName[] permissions) => scope.ChangePermissionsAsync(userId, permissions, RBACChange.Remove);
        public Task SyncPermissionsAsync(params PermissionName[] permissions) => scope.ChangePermissionsAsync(userId, permissions, RBACChange.Sync);
    }

    private void RequireWritableUser(long userId)
    {
        RequireScope();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
    }

    private Task ChangeRolesAsync(long userId, RoleName[] roles, RBACChange change)
    {
        RequireWritableUser(userId);
        return store.ChangeRolesAsync(userId, TeamId, roles.Select(role => role.Value).ToHashSet(StringComparer.Ordinal), change);
    }

    private Task ChangePermissionsAsync(long userId, PermissionName[] permissions, RBACChange change)
    {
        RequireWritableUser(userId);
        return store.ChangePermissionsAsync(userId, TeamId, Names(permissions), change);
    }
}

internal abstract class AccessChecks : IAccess
{
    protected abstract Task<RBACGrants?> GrantsAsync();

    public async Task<bool> HasRoleAsync(RoleName role)
        => (await GrantsAsync())?.Roles.Contains(role.Value) == true;

    public async Task<bool> HasAnyRoleAsync(params RoleName[] roles)
    {
        var grants = await GrantsAsync();
        return grants != null && roles.Any(role => grants.Roles.Contains(role.Value));
    }

    public async Task<bool> HasAllRolesAsync(params RoleName[] roles)
    {
        if (roles.Length == 0)
        {
            return false;
        }

        var grants = await GrantsAsync();
        return grants != null && roles.All(role => grants.Roles.Contains(role.Value));
    }

    public async Task<bool> HasPermissionAsync(PermissionName permission)
        => (await GrantsAsync())?.Permissions.Contains(permission.Value) == true;

    public async Task<bool> HasAnyPermissionAsync(params PermissionName[] permissions)
    {
        var grants = await GrantsAsync();
        return grants != null && permissions.Any(permission => grants.Permissions.Contains(permission.Value));
    }

    public async Task<bool> HasAllPermissionsAsync(params PermissionName[] permissions)
    {
        if (permissions.Length == 0)
        {
            return false;
        }

        var grants = await GrantsAsync();
        return grants != null && permissions.All(permission => grants.Permissions.Contains(permission.Value));
    }
}

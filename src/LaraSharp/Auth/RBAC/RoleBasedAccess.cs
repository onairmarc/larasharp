namespace LaraSharp.Auth.RBAC;

internal sealed class RoleBasedAccess<TUser>(
    IRBACStore<TUser> store,
    Func<long?> currentUser,
    ITenantProvider? tenant = null) : AccessChecks, IRBAC<TUser> where TUser : Authenticatable
{
    private IRBACStore<TUser> Store { get; } = store;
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

        return new RoleBasedAccess<TUser>(Store, currentUser, tenant) { TeamId = id };
    }

    public IRBAC<TUser> ForCurrentTenant()
        => tenant?.TenantId is long id
            ? ForTeam(id)
            : new RoleBasedAccess<TUser>(Store, currentUser) { MissingTenant = true };

    public IUserAccess ForUser(TUser user) => new UserAccess(this, user.Id);

    public IPermissionAssignments ForRole(RoleName role)
    {
        RequireScope();
        if (TeamId.HasValue)
        {
            throw new InvalidOperationException("Role permissions apply globally. Use the unscoped RBAC service.");
        }

        return new RoleAccess(Store, role);
    }

    protected override Task<RBACGrants?> GrantsAsync() => GrantsAsync(currentUser());

    private async Task<RBACGrants?> GrantsAsync(long? userId)
    {
        if (MissingTenant || userId is not > 0)
        {
            return null;
        }

        return await Store.GetAsync(userId.Value, TeamId);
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
        Task IPermissionAssignments.ChangePermissionsAsync(RBACChange change, PermissionName[] permissions)
            => store.ChangeRolePermissionsAsync(role.Value, Names(permissions), change);
    }

    private sealed class UserAccess(RoleBasedAccess<TUser> scope, long userId) : AccessChecks, IUserAccess
    {
        protected override Task<RBACGrants?> GrantsAsync() => scope.GrantsAsync(userId);

        Task IUserAccess.ChangeRolesAsync(RBACChange change, RoleName[] roles)
        {
            RequireWritableUser();
            var names = roles.Select(role => role.Value).ToHashSet(StringComparer.Ordinal);
            return scope.Store.ChangeRolesAsync(userId, scope.TeamId, names, change);
        }

        Task IPermissionAssignments.ChangePermissionsAsync(RBACChange change, PermissionName[] permissions)
        {
            RequireWritableUser();
            return scope.Store.ChangePermissionsAsync(userId, scope.TeamId, Names(permissions), change);
        }

        private void RequireWritableUser()
        {
            scope.RequireScope();
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        }
    }
}

internal abstract class AccessChecks : IAccess
{
    protected abstract Task<RBACGrants?> GrantsAsync();

    public async Task<bool> HasRoleAsync(RoleName role)
        => (await GrantsAsync())?.Roles.Contains(role.Value) == true;

    public async Task<bool> HasAnyRoleAsync(params RoleName[] roles)
        => roles.Length > 0 && await GrantsAsync() is { } grants && roles.Any(role => grants.Roles.Contains(role.Value));

    public async Task<bool> HasAllRolesAsync(params RoleName[] roles)
        => roles.Length > 0 && await GrantsAsync() is { } grants && roles.All(role => grants.Roles.Contains(role.Value));

    public async Task<bool> HasPermissionAsync(PermissionName permission)
        => (await GrantsAsync())?.Permissions.Contains(permission.Value) == true;

    public async Task<bool> HasAnyPermissionAsync(params PermissionName[] permissions)
        => permissions.Length > 0 && await GrantsAsync() is { } grants && permissions.Any(permission => grants.Permissions.Contains(permission.Value));

    public async Task<bool> HasAllPermissionsAsync(params PermissionName[] permissions)
        => permissions.Length > 0 && await GrantsAsync() is { } grants && permissions.All(permission => grants.Permissions.Contains(permission.Value));
}

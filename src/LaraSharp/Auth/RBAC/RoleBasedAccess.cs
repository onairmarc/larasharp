namespace LaraSharp.Auth.RBAC;

internal sealed class RoleBasedAccess<TUser>(
    IRBACStore<TUser> store,
    Func<PrincipalId?> currentPrincipal,
    ITenantProvider? tenant = null,
    Func<string, bool>? tokenAllows = null) : IRBAC<TUser> where TUser : Authenticatable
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

        return new RoleBasedAccess<TUser>(Store, currentPrincipal, tenant, tokenAllows) { TeamId = id };
    }

    public IRBAC<TUser> ForCurrentTenant()
        => tenant?.TenantId is long id
            ? ForTeam(id)
            : new RoleBasedAccess<TUser>(Store, currentPrincipal, tenant, tokenAllows) { MissingTenant = true };

    public IUserRoles ForUser(TUser user) => new UserRoles(this, new PrincipalId(user.Id));

    public IUserRoles ForServiceAccount(ServiceAccount account) => new UserRoles(this, new PrincipalId(account.Id, IsServiceAccount: true));

    public IPermissionAssignments ForRole(RoleName role)
    {
        RequireScope();
        if (TeamId.HasValue)
        {
            throw new InvalidOperationException("Role permissions apply globally. Use the unscoped RBAC service.");
        }

        return new RoleAccess(Store, role);
    }

    public Task<bool> HasPermissionAsync(PermissionName permission) => HasAllPermissionsAsync(permission);

    public Task<bool> HasAnyPermissionAsync(params PermissionName[] permissions) => CheckAsync(permissions, requireAll: false);

    public Task<bool> HasAllPermissionsAsync(params PermissionName[] permissions) => CheckAsync(permissions, requireAll: true);

    private async Task<bool> CheckAsync(PermissionName[] permissions, bool requireAll)
    {
        if (permissions.Length == 0 || MissingTenant || currentPrincipal() is not { Id: > 0 } principal)
        {
            return false;
        }

        var grants = await Store.GetAsync(principal, TeamId);
        bool Allowed(PermissionName permission) => grants.Permissions.Contains(permission.Value) && (tokenAllows?.Invoke(permission.Value) ?? true);

        return requireAll ? permissions.All(Allowed) : permissions.Any(Allowed);
    }

    private void RequireScope()
    {
        if (MissingTenant)
        {
            throw new InvalidOperationException("RBAC requires a current tenant for this scope.");
        }
    }

    private sealed class RoleAccess(IRBACStore<TUser> store, RoleName role) : IPermissionAssignments
    {
        Task IPermissionAssignments.ChangePermissionsAsync(RBACChange change, PermissionName[] permissions)
            => store.ChangeRolePermissionsAsync(role.Value, permissions.Select(permission => permission.Value).ToHashSet(StringComparer.Ordinal), change);
    }

    private sealed class UserRoles(RoleBasedAccess<TUser> scope, PrincipalId principal) : IUserRoles
    {
        Task IUserRoles.ChangeRolesAsync(RBACChange change, RoleName[] roles)
        {
            scope.RequireScope();
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(principal.Id);
            var names = roles.Select(role => role.Value).ToHashSet(StringComparer.Ordinal);
            return scope.Store.ChangeRolesAsync(principal, scope.TeamId, names, change);
        }
    }
}

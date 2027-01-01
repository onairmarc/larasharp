namespace LaraSharp.Auth.RBAC;

internal sealed record RoleBasedAccess<TUser>(
    IRBACStore Store,
    Func<PrincipalId?> CurrentPrincipal,
    ITenantProvider? Tenant = null,
    Func<string, bool>? TokenAllows = null) : IRBAC where TUser : Authenticatable
{
    private long? TeamId { get; init; }
    private bool MissingTenant { get; init; }

    public IRBAC ForTeam(long id)
    {
        RequireScope();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        if (TeamId.HasValue && TeamId != id)
        {
            throw new InvalidOperationException("The team ID conflicts with the selected RBAC scope.");
        }

        return this with { TeamId = id };
    }

    public IRBAC ForCurrentTenant()
        => Tenant?.TenantId is long id
            ? ForTeam(id)
            : this with { MissingTenant = true };

    public RoleAssignments For(IPrincipalIdentity owner)
    {
        var principal = PrincipalId.From<TUser>(owner);
        return new RoleAssignments((change, roles) =>
        {
            RequireScope();
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(principal.Id);
            var names = roles.Select(role => role.Value).ToHashSet(StringComparer.Ordinal);
            return Store.ChangeRolesAsync(principal, TeamId, names, change);
        });
    }

    public RolePermissions ForRole(RoleName role)
    {
        RequireScope();
        if (TeamId.HasValue)
        {
            throw new InvalidOperationException("Role permissions apply globally. Use the unscoped RBAC service.");
        }

        return new RolePermissions((change, permissions) =>
        {
            var names = permissions.Select(permission => permission.Value).ToHashSet(StringComparer.Ordinal);
            return Store.ChangeRolePermissionsAsync(role.Value, names, change);
        });
    }

    public Task<bool> HasPermissionAsync(PermissionName permission) => HasAllPermissionsAsync(permission);

    public Task<bool> HasAnyPermissionAsync(params PermissionName[] permissions) => CheckAsync(permissions, requireAll: false);

    public Task<bool> HasAllPermissionsAsync(params PermissionName[] permissions) => CheckAsync(permissions, requireAll: true);

    private async Task<bool> CheckAsync(PermissionName[] permissions, bool requireAll)
    {
        if (permissions.Length == 0 || MissingTenant || CurrentPrincipal() is not { Id: > 0 } principal)
        {
            return false;
        }

        var grants = await Store.GetAsync(principal, TeamId);
        bool Allowed(PermissionName permission)
            => grants.Permissions.Contains(permission.Value) && (TokenAllows?.Invoke(permission.Value) ?? true);

        return requireAll ? permissions.All(Allowed) : permissions.Any(Allowed);
    }

    private void RequireScope()
    {
        if (MissingTenant)
        {
            throw new InvalidOperationException("RBAC requires a current tenant for this scope.");
        }
    }
}

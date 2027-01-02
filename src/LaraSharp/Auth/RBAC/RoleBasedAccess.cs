using LaraSharp.Auth.RBAC.Database;

namespace LaraSharp.Auth.RBAC;

internal sealed record RoleBasedAccess<TUser>(
    IRBACStore Store,
    Func<PrincipalId?> CurrentPrincipal,
    ITenantProvider? Tenant = null,
    Func<string, bool>? TokenAllows = null) : IRBAC where TUser : Authenticatable
{
    private readonly record struct Scope(long? TeamId);

    // A missing tenant has no scope. A resolved scope without a team is global.
    private Scope? SelectedScope { get; init; } = new Scope(null);

    public IRBAC ForTeam(long id)
    {
        var scope = RequireScope();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);

        if (scope.TeamId.HasValue && scope.TeamId != id)
        {
            throw new InvalidOperationException("The team ID conflicts with the selected RBAC scope.");
        }

        return this with { SelectedScope = new Scope(id) };
    }

    public IRBAC ForCurrentTenant()
        => Tenant?.TenantId is long id
            ? ForTeam(id)
            : this with { SelectedScope = null };

    public RoleAssignments For(IPrincipalIdentity owner)
    {
        var principal = PrincipalId.From<TUser>(owner);

        return new RoleAssignments((change, roles) =>
        {
            var scope = RequireScope();
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(principal.Id);
            var names = roles.Select(role => role.Value).ToHashSet(StringComparer.Ordinal);

            return Store.ChangeRolesAsync(principal, scope.TeamId, names, change);
        });
    }

    public RolePermissions ForRole(RoleName role)
    {
        if (RequireScope().TeamId.HasValue)
        {
            throw new InvalidOperationException("Role permissions apply globally. Use the unscoped RBAC service.");
        }

        return new RolePermissions((change, permissions) =>
        {
            var names = permissions.Select(permission => permission.Value).ToHashSet(StringComparer.Ordinal);

            return Store.ChangeRolePermissionsAsync(role.Value, names, change);
        });
    }

    public Task<bool> HasPermissionAsync(PermissionName permission)
        => HasAllPermissionsAsync(permission);

    public Task<bool> HasAnyPermissionAsync(params PermissionName[] permissions)
        => CheckAsync(permissions, requireAll: false);

    public Task<bool> HasAllPermissionsAsync(params PermissionName[] permissions)
        => CheckAsync(permissions, requireAll: true);

    private async Task<bool> CheckAsync(PermissionName[] permissions, bool requireAll)
    {
        if (permissions.Length == 0 || SelectedScope is not { } scope || CurrentPrincipal() is not { Id: > 0 } principal)
        {
            return false;
        }

        if (!TokenCanSatisfy(permissions, requireAll))
        {
            return false;
        }

        var granted = Store is EfRBACStore database
            ? await database.GetPermissionsAsync(principal, scope.TeamId, permissions)
            : (await Store.GetAsync(principal, scope.TeamId)).Permissions;

        bool Allowed(PermissionName permission)
            => granted.Contains(permission.Value) && (TokenAllows?.Invoke(permission.Value) ?? true);

        return requireAll ? permissions.All(Allowed) : permissions.Any(Allowed);
    }

    private bool TokenCanSatisfy(PermissionName[] permissions, bool requireAll)
    {
        if (TokenAllows is null)
        {
            return true;
        }

        foreach (var permission in permissions)
        {
            // An earlier grant can short-circuit the check before an uninitialized name.
            if (permission == default)
            {
                return true;
            }

            var allowed = TokenAllows(permission.Value);
            if (requireAll && !allowed)
            {
                return false;
            }

            if (!requireAll && allowed)
            {
                return true;
            }
        }

        return requireAll;
    }

    private Scope RequireScope()
        => SelectedScope ?? throw new InvalidOperationException("RBAC requires a current tenant for this scope.");
}

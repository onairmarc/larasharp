namespace LaraSharp.Auth.RBAC;

public sealed record RBACOptions
{
    public bool RegisterMigrations { get; set; } = true;
    public bool UseDatabaseStore { get; set; } = true;
    /// <summary>Reuse all grants per principal and team. Disable to query only the requested permissions on each check.</summary>
    public bool CacheGrantsPerRequest { get; set; } = true;
}

public interface IRBAC : IAccess
{
    IRBAC ForTeam(long id);

    /// <summary>Without a tenant, checks deny access and mutations throw.</summary>
    IRBAC ForCurrentTenant();

    RoleAssignments For(IPrincipalIdentity owner);

    /// <summary>Role definitions apply across teams. Change them through the unscoped service.</summary>
    RolePermissions ForRole(RoleName role);
}

/// <summary>Checks the current principal's permissions. When a token is present, it must allow each permission that counts toward a match.</summary>
public interface IAccess
{
    Task<bool> HasPermissionAsync(PermissionName permission);
    Task<bool> HasAnyPermissionAsync(params PermissionName[] permissions);
    Task<bool> HasAllPermissionsAsync(params PermissionName[] permissions);
}

public sealed class RoleAssignments(Func<RBACChange, RoleName[], Task> apply)
{
    public Task AssignRoleAsync(params RoleName[] roles)
        => apply(RBACChange.Add, roles);
    public Task RemoveRoleAsync(params RoleName[] roles)
        => apply(RBACChange.Remove, roles);
    public Task SyncRolesAsync(params RoleName[] roles)
        => apply(RBACChange.Sync, roles);
}

public sealed class RolePermissions(Func<RBACChange, PermissionName[], Task> apply)
{
    public Task GivePermissionAsync(params PermissionName[] permissions)
        => apply(RBACChange.Add, permissions);
    public Task RemovePermissionAsync(params PermissionName[] permissions)
        => apply(RBACChange.Remove, permissions);
    public Task SyncPermissionsAsync(params PermissionName[] permissions)
        => apply(RBACChange.Sync, permissions);
}

public interface ITenantProvider
{
    long? TenantId { get; }
}

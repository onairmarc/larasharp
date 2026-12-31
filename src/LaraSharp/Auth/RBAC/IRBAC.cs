namespace LaraSharp.Auth.RBAC;

public interface IRBAC<TUser> : IAccess where TUser : Authenticatable
{
    IRBAC<TUser> ForTeam(long id);

    /// <summary>Without a tenant, checks deny access and mutations throw.</summary>
    IRBAC<TUser> ForCurrentTenant();

    IUserAccess ForUser(TUser user);

    /// <summary>Role definitions apply across teams. Change them through the unscoped service.</summary>
    IPermissionAssignments ForRole(RoleName role);
}

public interface IAccess
{
    Task<bool> HasRoleAsync(RoleName role);
    Task<bool> HasAnyRoleAsync(params RoleName[] roles);
    Task<bool> HasAllRolesAsync(params RoleName[] roles);

    Task<bool> HasPermissionAsync(PermissionName permission);
    Task<bool> HasAnyPermissionAsync(params PermissionName[] permissions);
    Task<bool> HasAllPermissionsAsync(params PermissionName[] permissions);
}

public interface IUserAccess : IAccess, IPermissionAssignments
{
    Task AssignRoleAsync(params RoleName[] roles);
    Task RemoveRoleAsync(params RoleName[] roles);
    Task SyncRolesAsync(params RoleName[] roles);
}

public interface IPermissionAssignments
{
    Task GivePermissionAsync(params PermissionName[] permissions);
    Task RemovePermissionAsync(params PermissionName[] permissions);
    Task SyncPermissionsAsync(params PermissionName[] permissions);
}

public interface ITenantProvider
{
    long? TenantId { get; }
}

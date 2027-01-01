namespace LaraSharp.Auth.RBAC;

public sealed record RBACOptions
{
    public bool RegisterMigrations { get; set; } = true;
    public bool UseDatabaseStore { get; set; } = true;
}

public interface IRBAC<TUser> : IAccess where TUser : Authenticatable
{
    IRBAC<TUser> ForTeam(long id);

    /// <summary>Without a tenant, checks deny access and mutations throw.</summary>
    IRBAC<TUser> ForCurrentTenant();

    IUserRoles ForUser(TUser user);

    IUserRoles ForServiceAccount(ServiceAccount account);

    /// <summary>Role definitions apply across teams. Change them through the unscoped service.</summary>
    IPermissionAssignments ForRole(RoleName role);
}

/// <summary>Checks the current principal's permissions. When a token is present, it must allow each permission that counts toward a match.</summary>
public interface IAccess
{
    Task<bool> HasPermissionAsync(PermissionName permission);
    Task<bool> HasAnyPermissionAsync(params PermissionName[] permissions);
    Task<bool> HasAllPermissionsAsync(params PermissionName[] permissions);
}

public interface IUserRoles
{
    protected Task ChangeRolesAsync(RBACChange change, RoleName[] roles);

    Task AssignRoleAsync(params RoleName[] roles) => ChangeRolesAsync(RBACChange.Add, roles);
    Task RemoveRoleAsync(params RoleName[] roles) => ChangeRolesAsync(RBACChange.Remove, roles);
    Task SyncRolesAsync(params RoleName[] roles) => ChangeRolesAsync(RBACChange.Sync, roles);
}

public interface IPermissionAssignments
{
    protected Task ChangePermissionsAsync(RBACChange change, PermissionName[] permissions);

    Task GivePermissionAsync(params PermissionName[] permissions) => ChangePermissionsAsync(RBACChange.Add, permissions);
    Task RemovePermissionAsync(params PermissionName[] permissions) => ChangePermissionsAsync(RBACChange.Remove, permissions);
    Task SyncPermissionsAsync(params PermissionName[] permissions) => ChangePermissionsAsync(RBACChange.Sync, permissions);
}

public interface ITenantProvider
{
    long? TenantId { get; }
}

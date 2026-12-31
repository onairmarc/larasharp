namespace LaraSharp.Auth.RBAC;

public interface IRBACStore<TUser> where TUser : Authenticatable
{
    Task<RBACGrants> GetAsync(long userId, long? teamId);

    Task ChangeRolesAsync(long userId, long? teamId, IReadOnlyCollection<string> names, RBACChange change);

    Task ChangePermissionsAsync(long userId, long? teamId, IReadOnlyCollection<string> names, RBACChange change);

    Task ChangeRolePermissionsAsync(string role, IReadOnlyCollection<string> names, RBACChange change);
}

/// <summary>Effective roles and permissions, including permissions inherited from roles, for one user and scope.</summary>
public sealed record RBACGrants(IReadOnlySet<string> Roles, IReadOnlySet<string> Permissions);

public enum RBACChange
{
    Add,
    Remove,
    Sync
}

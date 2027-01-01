namespace LaraSharp.Auth.RBAC;

public interface IRBACStore
{
    Task<RBACGrants> GetAsync(PrincipalId principal, long? teamId);

    Task ChangeRolesAsync(PrincipalId principal, long? teamId, IReadOnlyCollection<string> names, RBACChange change);

    Task ChangeRolePermissionsAsync(string role, IReadOnlyCollection<string> names, RBACChange change);
}

/// <summary>Roles and the permissions they grant to one principal in one scope.</summary>
public sealed record RBACGrants(IReadOnlySet<string> Roles, IReadOnlySet<string> Permissions);

public enum RBACChange
{
    Add,
    Remove,
    Sync
}

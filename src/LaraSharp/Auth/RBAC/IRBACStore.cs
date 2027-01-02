using LaraSharp.Auth.RBAC.Database;

namespace LaraSharp.Auth.RBAC;

public interface IRBACStore
{
    Task<RBACGrants> GetAsync(PrincipalId principal, long? teamId);

    Task ChangeRolesAsync(PrincipalId principal, long? teamId, IReadOnlyCollection<string> names, RBACChange change);

    Task ChangeRolePermissionsAsync(string role, IReadOnlyCollection<string> names, RBACChange change);
}

internal static class RBACStoreExtensions
{
    internal static async Task<IReadOnlySet<string>> GetPermissionsAsync(this IRBACStore store, PrincipalId principal,
        long? teamId, PermissionName[] permissions)
    {
        if (store is EfRBACStore { CacheGrants: false } database)
        {
            return await database.QueryPermissionsAsync(principal, teamId, permissions);
        }

        // Request checks and direct store reads must share the same snapshot.
        return (await store.GetAsync(principal, teamId)).Permissions;
    }
}

/// <summary>Roles and the permissions they grant to one principal in one scope.</summary>
public sealed record RBACGrants(IReadOnlySet<string> Roles, IReadOnlySet<string> Permissions);

public enum RBACChange
{
    Add,
    Remove,
    Sync
}

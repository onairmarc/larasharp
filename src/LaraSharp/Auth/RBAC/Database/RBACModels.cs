namespace LaraSharp.Auth.RBAC.Database;

internal interface IRBACGrant
{
    long Id { get; }
    string Name { get; }
}

internal static class RBACModels
{
    internal const int MaxNameLength = 255;

    internal static IEnumerable<Type> Types =>
        [typeof(UserRole), typeof(UserPermission), typeof(RolePermission), typeof(Role), typeof(Permission)];
}

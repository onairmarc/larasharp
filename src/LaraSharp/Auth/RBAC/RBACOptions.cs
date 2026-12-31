namespace LaraSharp.Auth.RBAC;

public sealed record RBACOptions
{
    public bool PermissionsAsGates { get; set; }
    public bool RegisterMigrations { get; set; } = true;
    public bool UseDatabaseStore { get; set; } = true;
}

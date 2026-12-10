namespace Laravel.Database;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PublishedMigrationAttribute(string packageId) : Attribute
{
    public string PackageId { get; } = packageId;
}

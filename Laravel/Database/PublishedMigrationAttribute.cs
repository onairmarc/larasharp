namespace Laravel.Database;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public abstract class PublishedMigrationAttribute : Attribute
{
    public abstract Type PackageMigration { get; }
}

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PublishedMigrationAttribute<TPackageMigration> : PublishedMigrationAttribute
    where TPackageMigration : Migration
{
    public override Type PackageMigration => typeof(TPackageMigration);
}

namespace Laravel.Database.Migrations;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class GeneratedMigrationAttribute(Type declaration) : Attribute
{
    public Type Declaration { get; } = declaration;
}

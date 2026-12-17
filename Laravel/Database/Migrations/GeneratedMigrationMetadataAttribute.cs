namespace Laravel.Database.Migrations;

[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class GeneratedMigrationMetadataAttribute(Type declaration, int version, params string[] tables) : Attribute
{
    public Type Declaration { get; } = declaration;
    public int Version { get; } = version;
    public string[] Tables { get; } = tables;
    public Type? Wrapper { get; set; }
}

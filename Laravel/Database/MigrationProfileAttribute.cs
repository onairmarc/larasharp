namespace Laravel.Database;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class MigrationProfileAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

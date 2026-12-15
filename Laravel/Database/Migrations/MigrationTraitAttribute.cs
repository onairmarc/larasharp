namespace Laravel.Database.Migrations;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class MigrationTraitAttribute(string name, object? value = null) : Attribute
{
    public string Name { get; } = name;

    public object? Value { get; } = value;
}

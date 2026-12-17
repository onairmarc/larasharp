namespace Laravel.Database.Migrations;

public enum MigrationTagBehavior
{
    RequireAll,
    RequireAny
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface, AllowMultiple = true)]
public sealed class MigrationTagsAttribute(MigrationTagBehavior behavior, params string[] tags) : Attribute
{
    public MigrationTagBehavior Behavior { get; } = behavior;

    public string[] Tags { get; } = tags;
}

namespace Laravel.Database;

public enum MigrationTagBehavior
{
    RequireAll,
    RequireAny
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface, AllowMultiple = true)]
public sealed class MigrationTagsAttribute : Attribute
{
    public MigrationTagsAttribute(params string[] tags) : this(MigrationTagBehavior.RequireAll, tags)
    {
    }

    public MigrationTagsAttribute(MigrationTagBehavior behavior, params string[] tags)
    {
        Behavior = behavior;
        Tags = tags;
    }

    public MigrationTagBehavior Behavior { get; }

    public string[] Tags { get; }
}

namespace Laravel.Database.Migrations;

public enum MigrationTransactionBehavior
{
    Default,
    None
}

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class MigrationVersionAttribute(long version) : Attribute
{
    public long Version { get; } = version;

    public string? Description { get; set; }

    public MigrationTransactionBehavior TransactionBehavior { get; set; }

    public bool IsBreakingChange { get; set; }
}

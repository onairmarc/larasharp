namespace Laravel.Database;

public enum MigrationTransactionBehavior
{
    Default,
    None
}

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public class MigrationVersionAttribute(long version, string migrationId) : Attribute
{
    public long Version { get; } = version;

    public string MigrationId { get; } = migrationId;

    public string? Description { get; set; }

    public MigrationTransactionBehavior TransactionBehavior { get; set; }

    public bool IsBreakingChange { get; set; }
}

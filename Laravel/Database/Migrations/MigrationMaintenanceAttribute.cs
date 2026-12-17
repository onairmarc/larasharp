namespace Laravel.Database.Migrations;

public enum MigrationStage
{
    BeforeAll,
    BeforeEach,
    AfterEach,
    BeforeProfiles,
    AfterAll
}

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class MigrationMaintenanceAttribute(MigrationStage stage) : Attribute
{
    public MigrationStage Stage { get; } = stage;

    public MigrationTransactionBehavior TransactionBehavior { get; set; }
}

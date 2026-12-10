using Laravel.Database;

namespace Laravel.Tests.TestSupport;

internal abstract class PartialOwnedMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.CreateTable("owned_partial").Int64("id");
        operations.CreateTable("owned_conflict").Int64("id");
    }

    public override void Down(MigrationOperations operations)
    {
        operations.DropTable("owned_partial");
        operations.DropTable("owned_conflict");
    }
}

[MigrationVersion(20261208020, "owned-transactional")]
internal sealed class TransactionalOwnedMigration : PartialOwnedMigration;

[MigrationVersion(20261208020, "owned-nontransactional", TransactionBehavior = MigrationTransactionBehavior.None)]
internal sealed class NontransactionalOwnedMigration : PartialOwnedMigration;

[MigrationVersion(20261208021, "owned-described", Description = "Owned metadata description")]
internal sealed class DescribedOwnedMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("owned_described").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("owned_described");
}

[MigrationVersion(20261208022, "owned-breaking", IsBreakingChange = true)]
internal sealed class BreakingOwnedMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("owned_breaking").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("owned_breaking");
}

internal abstract class PartialOwnedRollback : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("owned_rollback_partial").Int64("id");

    public override void Down(MigrationOperations operations)
    {
        operations.DropTable("owned_rollback_partial");
        operations.DropTable("owned_rollback_missing");
    }
}

[MigrationVersion(20261208023, "owned-rollback-transactional")]
internal sealed class TransactionalOwnedRollback : PartialOwnedRollback;

[MigrationVersion(20261208023, "owned-rollback-nontransactional", TransactionBehavior = MigrationTransactionBehavior.None)]
internal sealed class NontransactionalOwnedRollback : PartialOwnedRollback;

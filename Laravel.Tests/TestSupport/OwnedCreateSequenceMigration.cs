using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209014, "create-owned-sequence")]
public sealed class OwnedCreateSequenceMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Create.Sequence("owned_sequence").InSchema("app").IncrementBy(2).MinValue(1).MaxValue(100).StartWith(3).Cache(5).Cycle();

    public override void Down(MigrationOperations operations) =>
        operations.Delete.Sequence("owned_sequence").InSchema("app");
}

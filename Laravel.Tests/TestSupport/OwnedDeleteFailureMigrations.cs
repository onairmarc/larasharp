using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209006, "delete-missing-table")]
public sealed class OwnedDeleteMissingTableMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.Delete.Table("missing_owned");

    public override void Down(MigrationOperations operations) { }
}

[MigrationVersion(20261209007, "delete-unsupported-sequence")]
public sealed class OwnedDeleteSequenceMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.Delete.Sequence("owned_sequence");

    public override void Down(MigrationOperations operations) { }
}

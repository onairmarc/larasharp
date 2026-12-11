using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209006)]
public sealed class OwnedDeleteMissingTableMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.Delete.Table("missing_owned");

    public override void Down(MigrationOperations operations) { }
}

[MigrationVersion(20261209007)]
public sealed class OwnedDeleteSequenceMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.Delete.Sequence("owned_sequence");

    public override void Down(MigrationOperations operations) { }
}

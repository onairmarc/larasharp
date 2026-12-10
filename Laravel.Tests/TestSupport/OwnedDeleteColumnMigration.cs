using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209009, "delete-owned-column")]
public sealed class OwnedDeleteColumnMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Delete.Column("discarded").FromTable("delete_column_source");

    public override void Down(MigrationOperations operations) { }
}

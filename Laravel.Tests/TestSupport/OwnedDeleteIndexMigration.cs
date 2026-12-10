using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209008, "delete-owned-index")]
public sealed class OwnedDeleteIndexMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Delete.Index("delete_test_index").OnTable("delete_index_source").WithOptions();

    public override void Down(MigrationOperations operations) { }
}

using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209005, "delete-owned-table")]
public sealed class OwnedDeleteTableMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.CreateTable("delete_owned").Int64("id");
        operations.Delete.Table("delete_owned");
        operations.Delete.Table("missing_owned").IfExists();
    }

    public override void Down(MigrationOperations operations)
    {
        operations.CreateTable("delete_owned").Int64("id");
    }
}

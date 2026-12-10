using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209015, "create-owned-index")]
public sealed class OwnedCreateIndexMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.CreateTable("indexed_items").Int64("first").Int64("second");
        var column = operations.Create.Index("items_index").OnTable("indexed_items").OnColumn("first").Descending();
        column.CurrentColumn.Name = "second";
        column.OnColumn("first").Ascending().WithOptions().Unique();
    }

    public override void Down(MigrationOperations operations)
    {
        operations.Delete.Index("items_index").OnTable("indexed_items");
        operations.DropTable("indexed_items");
    }
}

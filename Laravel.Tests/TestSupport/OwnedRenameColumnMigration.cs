using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209002, "rename-owned-column")]
public sealed class OwnedRenameColumnMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.CreateTable("rename_columns").Int64("old_id");
        operations.Rename.Column("old_id").OnTable("rename_columns").To("new_id");
    }

    public override void Down(MigrationOperations operations)
    {
        operations.Rename.Column("new_id").OnTable("rename_columns").To("old_id");
        operations.DropTable("rename_columns");
    }
}

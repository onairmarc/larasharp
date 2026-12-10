using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209001, "rename-owned-table")]
public sealed class OwnedRenameMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.CreateTable("rename_before").Int64("id");
        operations.Rename.Table("rename_before").To("rename_after");
    }

    public override void Down(MigrationOperations operations)
    {
        operations.Rename.Table("rename_after").To("rename_before");
        operations.DropTable("rename_before");
    }
}

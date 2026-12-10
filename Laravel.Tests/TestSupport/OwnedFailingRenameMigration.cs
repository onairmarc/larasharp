using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209003, "rename-missing-table")]
public sealed class OwnedFailingRenameMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Rename.Table("missing_table").To("renamed_table");

    public override void Down(MigrationOperations operations) =>
        operations.Rename.Table("renamed_table").To("missing_table");
}

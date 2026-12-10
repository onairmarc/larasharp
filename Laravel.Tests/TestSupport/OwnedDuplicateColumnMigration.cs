using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209031, "duplicate-owned-column")]
public sealed class OwnedDuplicateColumnMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.Create.Table("duplicate_column").WithColumn("id").AsInt64();
        operations.Create.Column("id").OnTable("duplicate_column").AsInt64();
    }

    public override void Down(MigrationOperations operations) => operations.Delete.Table("duplicate_column");
}

using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209102)]
public sealed class OwnedEmptyTableNameMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.Create.Table("").WithColumn("id").AsInt64();

    public override void Down(MigrationOperations operations) { }
}

[MigrationVersion(20261209103)]
public sealed class OwnedEmptyTableMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.Create.Table("owned_no_columns");

    public override void Down(MigrationOperations operations) { }
}

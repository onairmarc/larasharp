using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209107, "alter-owned-default")]
public sealed class OwnedAlterDefaultMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Alter.Column("name").OnTable("alter_column_test").AsString(80).WithDefaultValue("updated");

    public override void Down(MigrationOperations operations) =>
        operations.Alter.Column("name").OnTable("alter_column_test").AsString(80).WithDefaultValue("old");
}

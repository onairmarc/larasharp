using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209031, "alter-owned-column")]
public sealed class OwnedAlterColumnMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Alter.Column("name").OnTable("alter_column_test").AsString(120).NotNullable();

    public override void Down(MigrationOperations operations) =>
        operations.Alter.Column("name").OnTable("alter_column_test").AsString(80).Nullable();
}

using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209090, "create-column-existing-rows")]
public sealed class OwnedCreateColumnExistingRowsMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Create.Column("name").OnTable("existing_rows").AsString(80).NotNullable().SetExistingRowsTo("old");

    public override void Down(MigrationOperations operations) => operations.Delete.Column("name").FromTable("existing_rows");
}

[MigrationVersion(20261209091, "alter-table-existing-rows")]
public sealed class OwnedAlterTableExistingRowsMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Alter.Table("existing_rows").AddColumn("name").AsString(80).NotNullable().SetExistingRowsTo("old")
            .AddColumn("note").AsString(40).Nullable();

    public override void Down(MigrationOperations operations) => operations.Delete.Column("name").FromTable("existing_rows");
}

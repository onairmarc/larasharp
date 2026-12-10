using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209030, "create-owned-column")]
public sealed class OwnedCreateColumnMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.Create.Table("column_test").WithColumn("id").AsInt64().PrimaryKey();
        operations.Create.Column("name").OnTable("column_test").AsString(80).NotNullable().WithDefaultValue("new");
        operations.Alter.Table("column_test").AddColumn("active").AsBoolean().NotNullable().WithDefaultValue(true)
            .AddColumn("note").AsString(40).Nullable();
    }

    public override void Down(MigrationOperations operations)
    {
        operations.Delete.Column("name").FromTable("column_test");
        operations.Delete.Table("column_test");
    }
}

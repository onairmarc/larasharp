using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209016, "create-owned-table")]
public sealed class OwnedCreateTableMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Create.Table("owned_table")
            .WithColumn("id").AsInt64().PrimaryKey().Identity()
            .WithColumn("name").AsString(80).NotNullable().WithDefaultValue("unknown")
            .WithColumn("active").AsBoolean().Nullable()
            .WithColumn("amount").AsColumnDataType(new OwnedColumnDataType { Type = System.Data.DbType.Decimal, Size = 10, Precision = 2 }).NotNullable().WithDefaultValue(0)
            .WithColumn("created_at").AsDateTime().WithDefault(MigrationSystemMethod.CurrentDateTime)
            .WithColumn("reference").AsAnsiString(40).Nullable().Unique("uq_owned_table_reference");

    public override void Down(MigrationOperations operations) => operations.Delete.Table("owned_table");
}

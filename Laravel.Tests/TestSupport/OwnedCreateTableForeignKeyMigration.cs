using System.Data;
using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209017, "create-table-foreign-key")]
public sealed class OwnedCreateTableForeignKeyMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Create.Table("dependent")
            .WithColumn("owner_id").AsInt64().ForeignKey("fk_owner", "owners", "id")
            .OnDelete(Rule.Cascade).OnUpdate(Rule.Cascade);

    public override void Down(MigrationOperations operations) => operations.Delete.Table("dependent");
}

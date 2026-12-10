using System.Data;
using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209016, "create-owned-foreign-key")]
public sealed class OwnedCreateForeignKeyMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Create.ForeignKey("fk_owned").FromTable("child").ForeignColumn("parent_id")
            .ToTable("parent").PrimaryColumn("id").OnDelete(Rule.Cascade).OnUpdate(Rule.None);

    public override void Down(MigrationOperations operations) => operations.Delete.ForeignKey("fk_owned").OnTable("child");
}

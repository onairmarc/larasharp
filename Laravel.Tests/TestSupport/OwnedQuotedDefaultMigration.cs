using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209032, "quoted-owned-default")]
public sealed class OwnedQuotedDefaultMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Create.Table("quoted_default")
            .WithColumn("value").AsString(100).WithDefaultValue("O'Brien'); DROP TABLE quoted_default; --");

    public override void Down(MigrationOperations operations) => operations.Delete.Table("quoted_default");
}

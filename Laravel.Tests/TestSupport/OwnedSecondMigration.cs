using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261208002, "create-owned-second")]
public sealed class OwnedSecondMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("owned_second").Int64("id").PrimaryKey();

    public override void Down(MigrationOperations operations) => operations.DropTable("owned_second");
}

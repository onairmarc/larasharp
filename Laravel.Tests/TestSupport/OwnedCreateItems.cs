using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261208001, "create-owned-items")]
public sealed class OwnedCreateItems : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.CreateTable("owned_items").Int64("id").PrimaryKey().Identity().String("name", 100).NotNullable();

    public override void Down(MigrationOperations operations) => operations.DropTable("owned_items");
}

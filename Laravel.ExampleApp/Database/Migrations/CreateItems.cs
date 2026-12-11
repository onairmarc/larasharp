using Laravel.Database;

namespace Laravel.ExampleApp.Database.Migrations;

[MigrationVersion(20261208001, "create-items")]
public sealed class CreateItems : Migration
{
    public override void Up(MigrationOperations operations)
        => operations.CreateTable("items")
            .Id()
            .String("name");

    public override void Down(MigrationOperations operations) => operations.DropTable("items");
}

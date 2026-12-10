using Laravel.Database;

namespace Laravel.ExampleApp.Database;

[MigrationVersion(20261208001, "create-items")]
public sealed class CreateItems : Migration
{
    public override void Up(MigrationOperations operations)
        => operations.CreateTable("items")
            .Int64("id").PrimaryKey().Identity()
            .String("name", 255).NotNullable();

    public override void Down(MigrationOperations operations) => operations.DropTable("items");
}

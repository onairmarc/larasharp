using Laravel.Database;

namespace Laravel.ExamplePackage.Database;

[MigrationVersion(20261211002, "create-package-widgets")]
internal sealed class CreatePackageWidgets : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("package_widgets").Int64("id").PrimaryKey();

    public override void Down(MigrationOperations operations) => operations.DropTable("package_widgets");
}

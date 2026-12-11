using Laravel.Database;
using Laravel.ExamplePackage.Database.Migrations;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261211001)]
public sealed class PackagePublishedItems : Migration
{
    public override void Up(MigrationOperations operations) => throw new InvalidOperationException("Package migration must not execute.");

    public override void Down(MigrationOperations operations) => throw new InvalidOperationException("Package migration must not execute.");
}

[PublishedMigration<PackagePublishedItems>]
[MigrationVersion(20261211001)]
public sealed class PublishedItems : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("published_items").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("published_items");
}

[PublishedMigration<PackagePublishedItems>]
[MigrationVersion(20261211001)]
public sealed class DuplicatePublishedItems : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("duplicate_published_items").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("duplicate_published_items");
}

[PublishedMigration<PackagePublishedOther>]
[MigrationVersion(20261211001)]
public sealed class MismatchedPublishedItems : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("mismatch_items").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("mismatch_items");
}

[MigrationVersion(20261211003)]
public sealed class PackagePublishedOther : Migration
{
    public override void Up(MigrationOperations operations) => throw new InvalidOperationException("Package migration must not execute.");

    public override void Down(MigrationOperations operations) => throw new InvalidOperationException("Package migration must not execute.");
}

[MigrationVersion(20261211002)]
public sealed class RenamedPackageWidgets : Migration
{
    public override void Up(MigrationOperations operations) => throw new InvalidOperationException("Package migration must not execute.");

    public override void Down(MigrationOperations operations) => throw new InvalidOperationException("Package migration must not execute.");
}

[PublishedMigration<CreatePackageWidgets>]
[MigrationVersion(20261211002)]
public sealed class PublishedPackageWidgets : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("package_widgets").Int64("id").PrimaryKey();

    public override void Down(MigrationOperations operations) => operations.DropTable("package_widgets");
}

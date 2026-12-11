using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209010)]
public sealed class OwnedDeleteUniqueMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Delete.UniqueConstraint("delete_unique").FromTable("delete_constraint_source");

    public override void Down(MigrationOperations operations) { }
}

[MigrationVersion(20261209011)]
public sealed class OwnedDeleteDefaultMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Delete.DefaultConstraint().OnTable("delete_constraint_source").OnColumn("id");

    public override void Down(MigrationOperations operations) { }
}

[MigrationVersion(20261209012)]
public sealed class OwnedDeleteForeignKeyMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Delete.ForeignKey("delete_foreign").OnTable("delete_constraint_source");

    public override void Down(MigrationOperations operations) { }
}

[MigrationVersion(20261209108)]
public sealed class OwnedDeletePrimaryKeyMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Delete.PrimaryKey("delete_primary").FromTable("delete_constraint_source");

    public override void Down(MigrationOperations operations) { }
}

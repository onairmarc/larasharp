using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209013, "create-owned-unique")]
public sealed class OwnedCreateConstraintMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Create.UniqueConstraint("create_unique").OnTable("create_constraint_source").Column("name");

    public override void Down(MigrationOperations operations) =>
        operations.Delete.UniqueConstraint("create_unique").FromTable("create_constraint_source");
}

[MigrationVersion(20261209109, "create-owned-primary-key")]
public sealed class OwnedCreatePrimaryKeyMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Create.PrimaryKey("create_primary").OnTable("create_constraint_source").Column("id");

    public override void Down(MigrationOperations operations) =>
        operations.Delete.PrimaryKey("create_primary").FromTable("create_constraint_source");
}

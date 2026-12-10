using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209106, "alter-owned-schema")]
public sealed class OwnedAlterSchemaMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Alter.Table("owned_table").InSchema("old_schema").ToSchema("new_schema");

    public override void Down(MigrationOperations operations) =>
        operations.Alter.Table("owned_table").InSchema("new_schema").ToSchema("old_schema");
}

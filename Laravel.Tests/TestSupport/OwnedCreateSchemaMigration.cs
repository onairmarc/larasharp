using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209015, "create-owned-schema")]
public sealed class OwnedCreateSchemaMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.Create.Schema("owned_schema");

    public override void Down(MigrationOperations operations) => operations.Delete.Schema("owned_schema");
}

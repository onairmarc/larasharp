using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261210008, "data-schema")]
public sealed class OwnedDataSchemaMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.Insert.IntoTable("records").InSchema("app").Row(new { id = 1 });
        operations.Update.Table("records").InSchema("app").Set(new { id = 2 }).Where(new { id = 1 });
        operations.Delete.FromTable("records").InSchema("app").Row(new { id = 2 });
    }

    public override void Down(MigrationOperations operations) { }
}

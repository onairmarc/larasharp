using Laravel.Database;

namespace Laravel.Tests.TestSupport;

public sealed class OwnedSchemaCallbackCounts
{
    public int UpCalls;
    public int DownCalls;
}

[MigrationVersion(20261209101, "owned-schema-callback-counts")]
public sealed class OwnedSchemaCallbackMigration(OwnedSchemaCallbackCounts counts) : Migration
{
    public override void Up(MigrationOperations operations)
    {
        Interlocked.Increment(ref counts.UpCalls);
        operations.Create.Table("owned_callback_test").WithColumn("id").AsInt64();
    }

    public override void Down(MigrationOperations operations)
    {
        Interlocked.Increment(ref counts.DownCalls);
        operations.Delete.Table("owned_callback_test");
    }
}

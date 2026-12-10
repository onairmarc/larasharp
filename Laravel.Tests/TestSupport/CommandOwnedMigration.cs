using Laravel.Database;

namespace Laravel.Tests.TestSupport;

internal sealed record CommandMigrationCallbacks(Action OnUp, Action OnDispose);

[MigrationVersion(20261208001, "command-owned")]
internal sealed class CommandOwnedMigration(CommandMigrationCallbacks callbacks) : Migration, IDisposable
{
    public override void Up(MigrationOperations operations)
    {
        callbacks.OnUp();
        operations.CreateTable("native_items").Int64("id").PrimaryKey();
    }

    public override void Down(MigrationOperations operations) => operations.DropTable("native_items");

    public void Dispose() => callbacks.OnDispose();
}

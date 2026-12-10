using Laravel.Database;
using Microsoft.Extensions.Hosting;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261208001, "cancel-during-migration")]
public sealed class CancelDuringOwnedMigration(IHostApplicationLifetime lifetime, Action onDispose) : Migration, IDisposable
{
    public override void Up(MigrationOperations operations)
    {
        lifetime.StopApplication();
        operations.CreateTable("native_items").Int64("id").PrimaryKey();
    }

    public override void Down(MigrationOperations operations) => operations.DropTable("native_items");

    public void Dispose() => onDispose();
}

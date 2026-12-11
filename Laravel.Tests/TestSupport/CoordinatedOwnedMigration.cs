using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261208010, "coordinated-owned")]
public sealed class CoordinatedOwnedMigration(CoordinatedMigrationCallbacks callbacks) : Migration, IDisposable
{
    public override void Up(MigrationOperations operations)
    {
        callbacks.Operation();
        operations.CreateTable("coordinated_owned").Int64("id");
    }

    public override void Down(MigrationOperations operations) => operations.DropTable("coordinated_owned");

    public void Dispose() => callbacks.Disposed();
}

public sealed record CoordinatedMigrationCallbacks(Action Operation, Action Disposed);

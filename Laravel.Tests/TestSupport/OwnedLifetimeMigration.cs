using Laravel.Database;

namespace Laravel.Tests.TestSupport;

internal sealed class OwnedMigrationLifetime
{
    public int Activations { get; set; }

    public int Disposals { get; set; }
}

[MigrationVersion(20261208005, "owned-lifetime")]
internal sealed class OwnedLifetimeMigration : Migration, IDisposable
{
    private readonly OwnedMigrationLifetime _lifetime;

    public OwnedLifetimeMigration(OwnedMigrationLifetime lifetime)
    {
        _lifetime = lifetime;
        _lifetime.Activations++;
    }

    public override void Up(MigrationOperations operations) => operations.CreateTable("owned_lifetime").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("owned_lifetime");

    public void Dispose() => _lifetime.Disposals++;
}

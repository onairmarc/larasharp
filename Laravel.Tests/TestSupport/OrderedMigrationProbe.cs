using Laravel.Database;
using Laravel.Foundation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Tests.TestSupport;

internal sealed class OrderedMigrationConfiguration(string connectionString, OrderedMigrationProbe probe, MigrationLockOptions options)
{
    public bool IncludePendingMigration { get; set; }

    public void Configure(ApplicationBuilder builder)
    {
        builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
            database => database.UseSqlite(connectionString),
            migrations =>
            {
                migrations.UseProvider(new SqliteMigrationProvider(), connectionString);
                migrations.AddMigration<OrderedPublishedMigration>();
                migrations.AddMigration<OrderedApplicationMigration>();
                if (IncludePendingMigration)
                    migrations.AddMigration<OrderedPendingMigration>();
            });
        builder.NativeBuilder.Services.AddPackageMigrations("ordered-package", typeof(OrderedPackageMigration));
        builder.NativeBuilder.Services.AddSingleton(probe);
        builder.NativeBuilder.Services.AddSingleton<IMigrationLockProvider>(probe);
        builder.NativeBuilder.Services.AddSingleton<IMigrationParameterSyntax>(probe);
        builder.NativeBuilder.Services.AddSingleton(options);
    }
}

[MigrationVersion(20261209003, "ordered-pending")]
internal sealed class OrderedPendingMigration : Migration
{
    public override void Up(MigrationOperations operations) => throw new InvalidOperationException("Pending migration must not execute.");
    public override void Down(MigrationOperations operations) => throw new InvalidOperationException("Pending migration must not execute.");
}

internal sealed class OrderedMigrationProbe : IMigrationLockProvider, IMigrationParameterSyntax
{
    public bool Held { get; private set; }
    public int IdentityChecks { get; private set; }
    public List<string> Calls { get; } = [];

    public void Record(string call)
    {
        if (!Held)
            throw new InvalidOperationException("Migration ran outside the lease.");
        Calls.Add(call);
    }

    public ValueTask<IMigrationLockLease> AcquireAsync(string resourceKey, TimeSpan leaseDuration, CancellationToken cancellationToken)
    {
        AssertNotHeld();
        Held = true;
        return ValueTask.FromResult<IMigrationLockLease>(new Lease(this));
    }

    public string ParameterName(int index) => $"p{index}";

    public string Placeholder(int index)
    {
        if (!Held)
            throw new InvalidOperationException("Identity check ran outside the lease.");
        IdentityChecks++;
        return $"@p{index}";
    }

    private void AssertNotHeld()
    {
        if (Held)
            throw new InvalidOperationException("Lease already held.");
    }

    private sealed class Lease(OrderedMigrationProbe probe) : IMigrationLockLease
    {
        public CancellationToken Lost => CancellationToken.None;

        public ValueTask DisposeAsync()
        {
            probe.Held = false;
            return ValueTask.CompletedTask;
        }
    }
}

[MigrationVersion(20261209001, "ordered-app")]
internal sealed class OrderedApplicationMigration(OrderedMigrationProbe probe) : Migration
{
    public override void Up(MigrationOperations operations)
    {
        probe.Record("application up");
        operations.CreateTable("ordered_application").Int64("id");
    }

    public override void Down(MigrationOperations operations)
    {
        probe.Record("application down");
        operations.DropTable("ordered_application");
    }
}

[MigrationVersion(20261209002, "ordered-package")]
internal sealed class OrderedPackageMigration : Migration
{
    public override void Up(MigrationOperations operations) => throw new InvalidOperationException("Package declaration must not execute.");
    public override void Down(MigrationOperations operations) => throw new InvalidOperationException("Package declaration must not execute.");
}

[PublishedMigration("ordered-package")]
[MigrationVersion(20261209002, "ordered-package")]
internal sealed class OrderedPublishedMigration(OrderedMigrationProbe probe) : Migration
{
    public override void Up(MigrationOperations operations)
    {
        probe.Record("published up");
        operations.CreateTable("ordered_published").Int64("id");
    }

    public override void Down(MigrationOperations operations)
    {
        probe.Record("published down");
        operations.DropTable("ordered_published");
    }
}

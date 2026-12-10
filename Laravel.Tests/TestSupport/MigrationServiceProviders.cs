using Laravel.Database;
using Laravel.Foundation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Tests.TestSupport;

internal sealed class MigrationProviderEvents
{
    public List<string> Calls { get; } = [];
}

internal sealed class ApplicationMigrationServiceProvider : Laravel.Foundation.ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
        Events(builder).Calls.Add("application register");
        var connection = builder.NativeBuilder.Configuration.GetConnectionString("DefaultConnection")!;
        builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connection),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connection);
                options.AddMigration<OwnedCreateItems>();
            });
    }

    public override void Boot(Application app) => app.NativeApp.Services.GetRequiredService<MigrationProviderEvents>().Calls.Add("application boot");

    private static MigrationProviderEvents Events(ApplicationBuilder builder) =>
        (MigrationProviderEvents)builder.NativeBuilder.Services.Single(item => item.ServiceType == typeof(MigrationProviderEvents)).ImplementationInstance!;
}

internal sealed class PackageMigrationServiceProvider : Laravel.Foundation.ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
        var events = (MigrationProviderEvents)builder.NativeBuilder.Services.Single(item =>
            item.ServiceType == typeof(MigrationProviderEvents)).ImplementationInstance!;
        events.Calls.Add("package register");
        builder.NativeBuilder.Services.AddPackageMigrations("example", typeof(OwnedSecondMigration));
    }

    public override void Boot(Application app) => app.NativeApp.Services.GetRequiredService<MigrationProviderEvents>().Calls.Add("package boot");
}

internal sealed class FailingPublicationProvider : Laravel.Foundation.ServiceProvider
{
    public override void Register(ApplicationBuilder builder) => throw new InvalidOperationException("Provider registration failed.");

    public override void Boot(Application app) => throw new InvalidOperationException("Boot must not run.");
}

using Laravel.ExamplePackage.Database.Migrations;
using Laravel.ExamplePackage.Routes;
using Laravel.ExamplePackage.Services;
using Laravel.Foundation;

namespace Laravel.ExamplePackage.Providers;

public sealed class ExamplePackageServiceProvider : ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
        builder.AddSingleton<PackageGreeting>()
            .WithMigrations(CreatePackageNotes.Registration)
            .WithRoutes<PackageRoutes>(prefix: "/example-package");
    }
}

using LaraSharp.ExamplePackage.Database.Migrations;
using LaraSharp.ExamplePackage.Routes;
using LaraSharp.ExamplePackage.Services;
using LaraSharp.Foundation;

namespace LaraSharp.ExamplePackage.Providers;

public sealed class ExamplePackageServiceProvider : ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
        builder.AddSingleton<PackageGreeting>()
            .WithMigrations(CreatePackageNotes.Registration)
            .WithRoutes<PackageRoutes>(prefix: "/example-package");
    }
}

using Laravel.Foundation;
using Laravel.Database;
using Laravel.ExamplePackage.Database.Migrations;
using Microsoft.Extensions.DependencyInjection;
using ServiceProvider = Laravel.Foundation.ServiceProvider;

namespace Laravel.ExamplePackage;

public sealed class ExamplePackageServiceProvider : ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
        builder.NativeBuilder.Services.AddSingleton<PackageGreeting>();
        builder.NativeBuilder.Services.AddPackageMigrations(typeof(CreatePackageWidgets));
        builder.NativeBuilder.Services.AddPackageMigrationSources("laravel.examplepackage",
            new MigrationSource(20261211002, "create-package-widgets", typeof(CreatePackageWidgets).Assembly,
                "Laravel.ExamplePackage.Database.Migrations.CreatePackageWidgets.cs.txt"));
        builder.WithRoutes<PackageRoutes>(prefix: "/example-package");
    }
}

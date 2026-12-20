using Laravel.Foundation;
using Microsoft.Extensions.DependencyInjection;
using ServiceProvider = Laravel.Foundation.ServiceProvider;

namespace Laravel.ExamplePackage;

public sealed class ExamplePackageServiceProvider : ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
        builder.NativeBuilder.Services.AddSingleton<PackageGreeting>();
        builder.WithMigrations(ExamplePackageMigrations.All);
        builder.WithRoutes<PackageRoutes>(prefix: "/example-package");
    }
}

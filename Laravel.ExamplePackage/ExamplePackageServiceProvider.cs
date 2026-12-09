using Microsoft.Extensions.DependencyInjection;

namespace Laravel.ExamplePackage;

public sealed class ExamplePackageServiceProvider : ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
        builder.NativeBuilder.Services.AddSingleton<PackageGreeting>();
        builder.WithRoutes<PackageRoutes>(prefix: "/example-package");
    }
}

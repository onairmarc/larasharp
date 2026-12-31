using LaraSharp.ExampleApp.Services;
using ApplicationBuilder = LaraSharp.Foundation.ApplicationBuilder;
using ServiceProvider = LaraSharp.Foundation.ServiceProvider;

namespace LaraSharp.ExampleApp.Providers;

public sealed class ExampleServiceProvider : ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
        => builder.AddSingleton<ExampleGreeting>();
}

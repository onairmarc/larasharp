using Laravel.ExampleApp.Database;
using Laravel.ExampleApp.Database.Migrations;
using ApplicationBuilder = Laravel.Foundation.ApplicationBuilder;
using ServiceProvider = Laravel.Foundation.ServiceProvider;

namespace Laravel.ExampleApp.Providers;

public sealed class ExampleServiceProvider : ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
        builder.AddSingleton<ExampleGreeting>();
        builder.WithDatabase<ExampleContext>(configureMigrations: options => options.ScanAssemblyContaining<CreateItems>());
    }
}

public sealed class ExampleGreeting
{
    public string Message => "Hello from Laravel for C#!";
}

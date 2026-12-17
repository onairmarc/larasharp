using Laravel.ExampleApp.Generated;
using Laravel.ExampleApp.Providers;
using Laravel.ExampleApp.Routes;
using Laravel.ExamplePackage;
using Microsoft.EntityFrameworkCore;
using ApplicationBuilder = Laravel.Foundation.ApplicationBuilder;

namespace Laravel.ExampleApp;

public static class ExampleApplication
{
    public static ApplicationBuilder Configure(string[] args)
        => Application.Configure(args)
            .WithDatabase<ExampleDbContext>(
                options => options.UseSqlite("Data Source=example.db"),
                models =>
                {
                    models.AddRegistry<Models>();
                    models.AddRegistry<ExamplePackage.Generated.Models>();
                })
            .WithProvider<ExamplePackageServiceProvider>()
            .WithProvider<ExampleServiceProvider>()
            .WithRoutes<WebRoutes>()
            .WithRoutes<ApiRoutes>(prefix: "/api");
}
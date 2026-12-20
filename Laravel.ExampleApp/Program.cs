using Laravel.Database.Migrations;
using Laravel.ExampleApp.Database;
using Laravel.ExampleApp.Database.Migrations;
using Laravel.ExampleApp.Generated;
using Laravel.ExampleApp.Providers;
using Laravel.ExampleApp.Routes;
using Laravel.ExamplePackage;

var builder = Laravel.Application.Configure(args)
    .WithDatabase<ExampleDbContext>(
        models: models =>
        {
            models.AddRegistry<Models>();
            models.AddRegistry<Laravel.ExamplePackage.Generated.Models>();
        },
        defaultConnectionString: "Data Source=example.db")
    .WithMigrations(new MigrationRegistry([
        CreateWidgets.Registration,
        AddWidgetDescription.Registration,
        LinkPackageNotes.Registration
    ]))
    .MigrateOnStartup()
    .WithProvider<ExamplePackageServiceProvider>()
    .WithProvider<ExampleServiceProvider>()
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>(prefix: "/api");

var app = await builder.BuildAsync();

await app.RunAsync();

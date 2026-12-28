using Laravel.Database.Migrations;
using Laravel.ExampleApp;
using Laravel.ExampleApp.Database;
using Laravel.ExampleApp.Database.Migrations;
using Laravel.ExampleApp.Providers;
using Laravel.ExampleApp.Routes;
using Laravel.ExamplePackage;

var builder = Laravel.Application.Configure(args)
    .WithDatabase<ExampleDbContext>(
        models: ExampleDbContext.ConfigureModels,
        defaultConnectionString: "Data Source=example.db")
    .WithAuth<User>(options => options.LoginPath = "/login")
    .WithMigrations(new MigrationRegistry([
        CreateWidgets.Registration,
        AddWidgetDescription.Registration,
        LinkPackageNotes.Registration,
        CreateUsers.Registration
    ]))
    .MigrateOnStartup()
    .WithProvider<ExamplePackageServiceProvider>()
    .WithProvider<ExampleServiceProvider>()
    .WithRoutes<WebRoutes>()
    .WithRoutes<AccountRoutes>()
    .WithRoutes<ApiRoutes>(prefix: "/api");

if (builder.NativeBuilder.Environment.IsDevelopment())
{
    builder.NativeBuilder.Services.Configure<DevelopmentUserOptions>(builder.NativeBuilder.Configuration.GetSection("DevelopmentUser"));
    builder.NativeBuilder.Services.AddHostedService<DevelopmentUserSeeder>();
}

var app = await builder.BuildAsync();

await app.RunAsync();

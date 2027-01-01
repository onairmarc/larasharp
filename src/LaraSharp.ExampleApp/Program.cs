using LaraSharp.ExampleApp.Database;
using LaraSharp.ExampleApp.Database.Migrations;
using LaraSharp.ExampleApp.Database.Seeders;
using LaraSharp.ExampleApp.Providers;
using LaraSharp.ExampleApp.Routes;
using LaraSharp.ExamplePackage.Providers;

var builder = LaraSharp.Application.Configure(args)
    .WithDatabase<ExampleDbContext>(
        models: ExampleDbContext.ConfigureModels,
        defaultConnectionString: "Data Source=example.db")
    .WithAuthentication(options => options.LoginPath = "/login")
    .WithApiTokens()
    .WithRBAC()
    .WithMigrations(
        CreateWidgets.Registration,
        AddWidgetDescription.Registration,
        LinkPackageNotes.Registration)
    .MigrateOnStartup()
    .WithProvider<ExamplePackageServiceProvider>()
    .WithProvider<ExampleServiceProvider>()
    .WithRoutes<WebRoutes>()
    .WithRoutes<AccountRoutes>()
    .WithRoutes<TokenRoutes>()
    .WithRoutes<WidgetRoutes>(prefix: "/api")
    .WithRoutes<ApiRoutes>(prefix: "/api");

if (builder.NativeBuilder.Environment.IsDevelopment())
{
    builder.NativeBuilder.Services.Configure<DevelopmentUserOptions>(builder.NativeBuilder.Configuration.GetSection("DevelopmentUser"));
    builder.NativeBuilder.Services.AddHostedService<DevelopmentUserSeeder>();
}

var app = await builder.BuildAsync();

await app.RunAsync();

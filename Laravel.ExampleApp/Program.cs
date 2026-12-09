using Laravel;
using Laravel.ExampleApp;
using Laravel.ExampleApp.Providers;
using Laravel.ExampleApp.Routes;
using Laravel.ExamplePackage;

var builder = Application.Configure(args)
    .WithProvider<ExamplePackageServiceProvider>()
    .WithProvider<ExampleServiceProvider>()
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>(prefix: "/api");

var app = await builder.BuildAsync();

await app.RunAsync();

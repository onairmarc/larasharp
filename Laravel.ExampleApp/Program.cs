using Laravel;
using Laravel.ExampleApp.Providers;
using Laravel.ExampleApp.Routes;
using Laravel.ExamplePackage;

return await Application.RunAsync(args, builder =>
{
    builder.WithProvider<ExamplePackageServiceProvider>()
        .WithProvider<ExampleServiceProvider>()
        .WithRoutes<WebRoutes>()
        .WithRoutes<ApiRoutes>(prefix: "/api");
});

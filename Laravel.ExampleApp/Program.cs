using Laravel;
using Laravel.ExampleApp;
using Laravel.ExampleApp.Routes;

var builder = Application.Configure(args)
    .WithProvider<ExampleServiceProvider>()
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>(prefix: "/api");

var app = builder.Build();

await app.RunAsync();

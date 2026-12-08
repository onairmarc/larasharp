using Laravel;
using Laravel.ExampleApp;
using Laravel.ExampleApp.Routes;

var builder = Application.Configure(args)
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>();

var app = builder.Build();

app.Routes.Group("/api")
    .WithMiddleware<ExampleMiddleware1>()
    .WithMiddleware<ExampleMiddleware2>()
    .WithMiddleware<ExampleMiddleware3>()
    .WithMiddleware<ExampleMiddleware4>();

await app.RunAsync();

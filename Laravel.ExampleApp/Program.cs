using Laravel;
using Laravel.ExampleApp;
using Laravel.ExampleApp.Routes;

var builder = Application.Configure(args)
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>();

var app = builder.Build();

app.Routes.Group("/api")
    .Middleware<ExampleMiddleware1>()
    .Middleware<ExampleMiddleware2>()
    .Middleware<ExampleMiddleware3>()
    .Middleware<ExampleMiddleware4>();

await app.RunAsync();

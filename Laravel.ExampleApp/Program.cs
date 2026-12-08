using Laravel;
using Laravel.ExampleApp;
using Laravel.ExampleApp.Controllers;
using Laravel.ExampleApp.Routes;

var builder = Application.Configure(args)
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>();

builder.NativeBuilder.Services.AddScoped<ExampleMiddleware>();
builder.NativeBuilder.Services.AddScoped<UsersController>();

var app = builder.Build();

app.Routes.Group("/api").Middleware<ExampleMiddleware>();

await app.RunAsync();

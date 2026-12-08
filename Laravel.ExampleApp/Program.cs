using Laravel;
using Laravel.ExampleApp;
using Laravel.ExampleApp.Routes;

var builder = Application.Configure(args)
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>();

builder.NativeBuilder.Services.AddScoped<ExampleMiddleware>();

var app = builder.Build();

await app.RunAsync();
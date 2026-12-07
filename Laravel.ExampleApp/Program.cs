using Laravel;
using Laravel.ExampleApp.Routes;

var app = Application.Configure(args)
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>()
    .Build();

await app.RunAsync();

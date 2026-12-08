using Laravel.ExampleApp.Controllers;
using Laravel.Routing;
using Microsoft.AspNetCore.Mvc;

namespace Laravel.ExampleApp.Routes;

public sealed class ApiRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.Group("/api", api =>
        {
            api.Get("/hello", () => Results.Ok(new { message = "Hello from Laravel for C#!" }))
                .Name("hello");
            api.GetAction<UsersController, IActionResult>("/users/{id}", controller => controller.Show(0))
                .Name("users.show");
            api.Middleware<ExampleMiddleware>();
        });
    }
}
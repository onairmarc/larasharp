using Laravel.ExampleApp.Controllers;
using Laravel.Routing;

namespace Laravel.ExampleApp.Routes;

public sealed class ApiRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        var api = routes.Group("/api");
        api.MapGet("/hello", () => Results.Ok(new { message = "Hello from Laravel for C#!" }))
            .WithName("hello");
        api.MapGet("/users/{id:int}", (int id, UsersController controller) => controller.Show(id))
            .WithName("users.show");
    }
}
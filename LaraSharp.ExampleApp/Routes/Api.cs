using LaraSharp.ExampleApp.Http.Controllers;
using LaraSharp.ExampleApp.Http.Middleware;
using LaraSharp.ExampleApp.Services;
using LaraSharp.Routing;

namespace LaraSharp.ExampleApp.Routes;

public sealed class ApiRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes
            .WithMiddleware<ExampleMiddleware>()
            .WithMiddleware<ExampleMiddleware2>()
            .WithMiddleware<ExampleMiddleware3>()
            .WithMiddleware<ExampleMiddleware4>()
            .Group(api =>
            {
                api.Get("/hello", (ExampleGreeting greeting) => Results.Ok(new { message = greeting.Message }))
                    .WithName("hello");

                api.Get("/users/{id:int}", (int id, UsersController controller) => controller.Show(id))
                    .WithName("users.show");
            });
    }
}

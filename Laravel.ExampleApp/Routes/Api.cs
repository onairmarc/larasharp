using Laravel.Routing;

namespace Laravel.ExampleApp.Routes;

public sealed class ApiRoutes : IRouteDefinition
{
    public void Map(IEndpointRouteBuilder routes)
    {
        routes.MapGroup("/api")
            .MapGet("/hello", () => Results.Ok(new { message = "Hello from Laravel for C#!" }))
            .WithName("hello");
    }
}

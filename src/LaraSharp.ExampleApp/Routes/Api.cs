using LaraSharp.Auth;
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
            .Group(MapEndpoints);
    }

    private static void MapEndpoints(Router api)
    {
        api.Get("/hello", (ExampleGreeting greeting) => Results.Ok(new { message = greeting.Message }))
            .WithName("hello");

        api.Get("/user", CurrentUserAsync)
            .RequireAuthorization()
            .DisableCookieRedirect();

        api.Get("/users/{id:int}", (int id, UsersController controller) => controller.Show(id))
            .WithName("users.show");
    }

    private static async Task<IResult> CurrentUserAsync(Auth<User> auth)
    {
        var user = await auth.UserAsync();

        return user is null
            ? Results.Unauthorized()
            : Results.Ok(new CurrentUser(user.Id, user.Email));
    }

    private sealed record CurrentUser(long Id, string Email);
}

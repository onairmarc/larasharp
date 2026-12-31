using LaraSharp.Auth;
using LaraSharp.Routing;

namespace LaraSharp.ExampleApp.Routes;

public sealed class TokenRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.MapCsrfCookie();
        routes.Post("/tokens", IssueAsync).RequireAuthorization().DisableCookieRedirect();
        routes.Delete("/api/token", RevokeAsync).RequireApiToken();
    }

    private static async Task<IResult> IssueAsync(Auth<User> auth, ApiTokens<User> tokens, HttpContext context)
    {
        if (await auth.UserAsync() is not { } user)
        {
            return Results.Unauthorized();
        }

        var token = await tokens.CreateTokenAsync(user, "Profile client", abilities: ["profile:read"], cancellationToken: context.RequestAborted);
        context.Response.Headers.CacheControl = "no-store";

        return Results.Ok(new TokenResponse(token.PlainTextToken));
    }

    private static async Task<IResult> RevokeAsync(ApiTokens<User> tokens, CancellationToken cancellationToken)
    {
        await tokens.RevokeCurrentTokenAsync(cancellationToken);

        return Results.NoContent();
    }

    private sealed record TokenResponse(string Token)
    {
        public override string ToString()
            => nameof(TokenResponse);
    }
}
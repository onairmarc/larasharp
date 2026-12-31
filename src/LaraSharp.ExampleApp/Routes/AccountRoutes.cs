using LaraSharp.Auth;
using LaraSharp.ExampleApp.Views;
using LaraSharp.Routing;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LaraSharp.ExampleApp.Routes;

public sealed class AccountRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.Get("/csrf-token", IssueCsrfToken);

        routes.Get("/login", ShowLoginForm).Guest();
        routes.Post("/login", LoginAsync).Guest();

        routes.Get("/profile", ProfileAsync).RequireAuthorization();
        routes.Post("/logout", LogoutAsync).RequireAuthorization();
    }

    private static CsrfToken IssueCsrfToken(HttpContext context, IAntiforgery antiforgery)
        => new(antiforgery.GetAndStoreTokens(context).RequestToken!);

    private static IResult ShowLoginForm(HttpContext context, IAntiforgery antiforgery)
    {
        var returnUrl = context.Request.Query["ReturnUrl"].ToString();
        var html = AccountViews.Login(antiforgery.GetAndStoreTokens(context), returnUrl);
        return Results.Content(html, "text/html", statusCode: StatusCodes.Status200OK);
    }

    private static async Task<IResult> LoginAsync(HttpContext context, Auth<User> auth, IAntiforgery antiforgery)
    {
        if (!context.Request.HasFormContentType)
        {
            return Results.BadRequest();
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        var email = form["email"].ToString().Trim();
        var password = form["password"].ToString();
        var remember = form["remember"] == "1";
        var returnUrl = form["ReturnUrl"].ToString();

        var result = await auth.AttemptAsync(email, password, remember);
        if (result.Succeeded)
        {
            return Results.LocalRedirect(RedirectHttpResult.IsLocalUrl(returnUrl) ? returnUrl : "/profile");
        }

        var html = AccountViews.Login(antiforgery.GetAndStoreTokens(context), returnUrl, email, remember);
        return Results.Content(html, "text/html", statusCode: StatusCodes.Status400BadRequest);
    }

    private static async Task<IResult> ProfileAsync(HttpContext context, Auth<User> auth, IAntiforgery antiforgery)
    {
        var user = await auth.UserAsync();

        if (user is null)
        {
            await auth.LogoutAsync();
            return Results.LocalRedirect("/login");
        }

        var html = AccountViews.Profile(antiforgery.GetAndStoreTokens(context), user.Email);
        return Results.Content(html, "text/html");
    }

    private static async Task<IResult> LogoutAsync(Auth<User> auth)
    {
        await auth.LogoutAsync();
        return Results.LocalRedirect("/");
    }

    private sealed record CsrfToken(string Token);
}

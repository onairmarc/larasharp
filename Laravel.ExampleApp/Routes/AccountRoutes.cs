using System.Text.Encodings.Web;
using Laravel.Auth;
using Laravel.Routing;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Laravel.ExampleApp.Routes;

public sealed class AccountRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.Get("/login", (HttpContext context, IAntiforgery antiforgery) =>
            LoginForm(context, antiforgery, context.Request.Query["ReturnUrl"].ToString())).Guest();
        routes.Post("/login", LoginAsync).Guest();
        routes.Get("/profile", ProfileAsync).RequireAuthorization();
        routes.Post("/logout", LogoutAsync).RequireAuthorization();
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

        return LoginForm(context, antiforgery, returnUrl, email, remember);
    }

    private static IResult LoginForm(HttpContext context, IAntiforgery antiforgery, string returnUrl, string? email = null, bool remember = false)
    {
        var error = email is null ? "" : "<p role=\"alert\">Sign-in failed. Check your email and password and try again.</p>";

        return Results.Content($"""
            <!doctype html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>Sign in</title>
            </head>
            <body><main>
                <h1>Sign in</h1>
                {error}
                <form method="post" action="/login">
                    {TokenField(context, antiforgery)}
                    <input type="hidden" name="ReturnUrl" value="{HtmlEncoder.Default.Encode(returnUrl)}">
                    <p><label>Email <input type="email" name="email" autocomplete="username" value="{HtmlEncoder.Default.Encode(email ?? "")}" required></label></p>
                    <p><label>Password <input type="password" name="password" autocomplete="current-password" required></label></p>
                    <p><label><input type="checkbox" name="remember" value="1" {(remember ? "checked" : "")}> Remember me</label></p>
                    <button type="submit">Sign in</button>
                </form>
                <p><a href="/">Home</a></p>
            </main></body>
            </html>
            """, "text/html", statusCode: email is null ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest);
    }

    private static async Task<IResult> ProfileAsync(HttpContext context, Auth<User> auth, IAntiforgery antiforgery)
    {
        var user = await auth.UserAsync();

        if (user is null)
        {
            await auth.LogoutAsync();
            return Results.LocalRedirect("/login");
        }

        return Results.Content($"""
            <!doctype html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>Your profile</title>
            </head>
            <body><main>
                <h1>Your profile</h1>
                <p>Signed in as {HtmlEncoder.Default.Encode(user.Email)}</p>
                <form method="post" action="/logout">
                    {TokenField(context, antiforgery)}
                    <button type="submit">Sign out</button>
                </form>
                <p><a href="/">Home</a></p>
            </main></body>
            </html>
            """, "text/html");
    }

    private static async Task<IResult> LogoutAsync(Auth<User> auth)
    {
        await auth.LogoutAsync();
        return Results.LocalRedirect("/");
    }

    private static string TokenField(HttpContext context, IAntiforgery antiforgery)
    {
        var tokens = antiforgery.GetAndStoreTokens(context);
        return $"""<input type="hidden" name="{HtmlEncoder.Default.Encode(tokens.FormFieldName)}" value="{HtmlEncoder.Default.Encode(tokens.RequestToken!)}">""";
    }
}

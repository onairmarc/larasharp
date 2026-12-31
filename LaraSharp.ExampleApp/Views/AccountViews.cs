using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Antiforgery;

namespace LaraSharp.ExampleApp.Views;

internal static class AccountViews
{
    public static string Login(AntiforgeryTokenSet tokens, string returnUrl, string? email = null, bool remember = false)
    {
        var error = email is null ? "" : "<p role=\"alert\">Sign-in failed. Check your email and password and try again.</p>";

        return $"""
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
                    {TokenField(tokens)}
                    <input type="hidden" name="ReturnUrl" value="{HtmlEncoder.Default.Encode(returnUrl)}">
                    <p><label>Email <input type="email" name="email" autocomplete="username" value="{HtmlEncoder.Default.Encode(email ?? "")}" required></label></p>
                    <p><label>Password <input type="password" name="password" autocomplete="current-password" required></label></p>
                    <p><label><input type="checkbox" name="remember" value="1" {(remember ? "checked" : "")}> Remember me</label></p>
                    <button type="submit">Sign in</button>
                </form>
                <p><a href="/">Home</a></p>
            </main></body>
            </html>
            """;
    }

    public static string Profile(AntiforgeryTokenSet tokens, string email)
    {
        return $"""
            <!doctype html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>Your profile</title>
            </head>
            <body><main>
                <h1>Your profile</h1>
                <p>Signed in as {HtmlEncoder.Default.Encode(email)}</p>
                <form method="post" action="/logout">
                    {TokenField(tokens)}
                    <button type="submit">Sign out</button>
                </form>
                <p><a href="/">Home</a></p>
            </main></body>
            </html>
            """;
    }

    private static string TokenField(AntiforgeryTokenSet tokens)
    {
        return $"""<input type="hidden" name="{HtmlEncoder.Default.Encode(tokens.FormFieldName)}" value="{HtmlEncoder.Default.Encode(tokens.RequestToken!)}">""";
    }
}

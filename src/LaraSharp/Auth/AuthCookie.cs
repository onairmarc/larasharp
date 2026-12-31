using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

internal static class AuthCookie<TUser> where TUser : Authenticatable
{
    internal static void Configure(CookieAuthenticationOptions cookie, BrowserAuthOptions options, CookieSecurePolicy secure)
    {
        cookie.Cookie.SecurePolicy = secure;
        cookie.ExpireTimeSpan = options.SessionLifetime;

        if (options.LoginPath is { } login)
        {
            cookie.LoginPath = login;
        }
        else
        {
            cookie.Events.OnRedirectToLogin = context => Respond(context.Response, StatusCodes.Status401Unauthorized);
        }

        cookie.Events.OnRedirectToAccessDenied = context => Respond(context.Response, StatusCodes.Status403Forbidden);
        cookie.Events.OnSigningIn = context => SetRememberLifetime(context, options.RememberLifetime);
        cookie.Events.OnValidatePrincipal = ValidatePrincipalAsync;
    }

    private static Task Respond(HttpResponse response, int status)
    {
        response.StatusCode = status;

        return Task.CompletedTask;
    }

    private static Task SetRememberLifetime(CookieSigningInContext context, TimeSpan lifetime)
    {
        var ticket = context.Properties;

        if (ticket.IsPersistent)
        {
            ticket.AllowRefresh = false;
            ticket.ExpiresUtc = ticket.IssuedUtc + lifetime;
        }

        return Task.CompletedTask;
    }

    private static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var manager = context.HttpContext.RequestServices.GetRequiredService<SignInManager<TUser>>();

        if (await manager.ValidateSecurityStampAsync(context.Principal) is null)
        {
            context.RejectPrincipal();
            await manager.SignOutAsync();
        }
    }
}
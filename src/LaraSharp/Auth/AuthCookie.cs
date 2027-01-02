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
        cookie.Events.OnValidatePrincipal = context => ValidatePrincipalAsync(context, options.UseSecurityStampProjection);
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

    private static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context, bool projectStamp)
    {
        var services = context.HttpContext.RequestServices;
        var manager = services.GetRequiredService<SignInManager<TUser>>();

        // Custom Identity services can impose additional validation requirements.
        var valid = projectStamp && context.Principal is { } principal &&
                    manager.GetType() == typeof(SignInManager<TUser>) && manager.UserManager.GetType() == typeof(UserManager<TUser>) &&
                    services.GetRequiredService<IUserStore<TUser>>() is UserStore<TUser> store
            ? await store.MatchesStampAsync(manager.UserManager.GetUserId(principal),
                principal.FindFirst(manager.Options.ClaimsIdentity.SecurityStampClaimType)?.Value, context.HttpContext.RequestAborted)
            : await manager.ValidateSecurityStampAsync(context.Principal) is not null;

        if (!valid)
        {
            context.RejectPrincipal();
            await manager.SignOutAsync();
        }
    }
}

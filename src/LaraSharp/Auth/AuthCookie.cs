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
        var manager = context.HttpContext.RequestServices.GetRequiredService<SignInManager<TUser>>();

        if (await HasValidStampAsync(context, manager, projectStamp))
        {
            return;
        }

        context.RejectPrincipal();
        await manager.SignOutAsync();
    }

    private static async Task<bool> HasValidStampAsync(CookieValidatePrincipalContext context, SignInManager<TUser> manager, bool projectStamp)
    {
        // Custom Identity services can impose additional validation requirements.
        if (!projectStamp || context.Principal is not { } principal ||
            manager.GetType() != typeof(SignInManager<TUser>) ||
            manager.UserManager.GetType() != typeof(UserManager<TUser>) ||
            context.HttpContext.RequestServices.GetRequiredService<IUserStore<TUser>>() is not UserStore<TUser> store)
        {
            return await manager.ValidateSecurityStampAsync(context.Principal) is not null;
        }

        var id = manager.UserManager.GetUserId(principal);
        var stamp = principal.FindFirst(manager.Options.ClaimsIdentity.SecurityStampClaimType)?.Value;

        return await store.MatchesStampAsync(id, stamp, context.HttpContext.RequestAborted);
    }
}

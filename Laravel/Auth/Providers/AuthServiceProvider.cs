using Laravel.Auth.Database.Migrations;
using Laravel.Database.Migrations;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Laravel.Auth.Providers;

internal sealed class AuthServiceProvider<TUser>(
    Func<IServiceProvider, DbContext> database,
    Action<BrowserAuthOptions>? configure) : Foundation.ServiceProvider where TUser : Authenticatable
{
    public override void Register(Foundation.ApplicationBuilder builder)
    {
        var options = new BrowserAuthOptions();
        configure?.Invoke(options);
        var (login, destination) = (options.LoginPath, options.AuthenticatedPath);
        var (session, remember) = (options.SessionLifetime, options.RememberLifetime);

        if ((login is not null && (!login.StartsWith('/') || !RedirectHttpResult.IsLocalUrl(login))) || !RedirectHttpResult.IsLocalUrl(destination))
        {
            throw new ArgumentException("Authentication redirects require local paths.", nameof(configure));
        }

        if (session <= TimeSpan.Zero || remember <= TimeSpan.Zero || remember > TimeSpan.FromDays(400))
        {
            throw new ArgumentOutOfRangeException(nameof(configure), "Use positive lifetimes and at most 400 days for remember me.");
        }

        if (options.RegisterMigrations)
        {
            builder.WithMigrations(new MigrationRegistry([CreateUsers.Registration]));
        }

        var services = builder.NativeBuilder.Services;

        services.AddScoped(provider => new GuestRedirect(destination, provider.GetRequiredService<Auth<TUser>>().Guest));
        services.AddSingleton<LoginThrottle>();
        services.AddScoped(provider => new Auth<TUser>(provider.GetRequiredService<SignInManager<TUser>>(),
            provider.GetRequiredService<LoginThrottle>()));
        services.TryAddScoped<IUserStore<TUser>>(provider => new UserStore<TUser>(database(provider)));
        services.AddIdentityCore<TUser>(identity => identity.User.RequireUniqueEmail = true).AddSignInManager();
        services.AddAuthorization();

        var secure = builder.NativeBuilder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;

        services.AddAntiforgery(csrf => csrf.Cookie.SecurePolicy = secure);
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddApplicationCookie().Configure(cookie =>
        {
            cookie.Cookie.SecurePolicy = secure;
            cookie.ExpireTimeSpan = session;

            if (login is not null)
            {
                cookie.LoginPath = login;
            }
            else
            {
                cookie.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;

                    return Task.CompletedTask;
                };
            }

            cookie.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;

                return Task.CompletedTask;
            };
            cookie.Events.OnSigningIn = context =>
            {
                if (!context.Properties.IsPersistent)
                {
                    return Task.CompletedTask;
                }

                context.Properties.AllowRefresh = false;
                context.Properties.ExpiresUtc = context.Properties.IssuedUtc + remember;

                return Task.CompletedTask;
            };
            cookie.Events.OnValidatePrincipal = async context =>
            {
                var manager = context.HttpContext.RequestServices.GetRequiredService<SignInManager<TUser>>();

                if (await manager.ValidateSecurityStampAsync(context.Principal) is null)
                {
                    context.RejectPrincipal();
                    await manager.SignOutAsync();
                }
            };
        });
    }

    public override void Boot(Application application)
    {
        var app = application.NativeApp;
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseAntiforgery();
        app.Use(async (context, next) =>
        {
            var endpoint = context.GetEndpoint();
            var method = context.Request.Method;
            var metadata = endpoint?.Metadata.GetMetadata<IAntiforgeryMetadata>();

            if (endpoint is not null && !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method)
                && metadata?.RequiresValidation != false)
            {
                // Native middleware validates opted-in form handlers. Other endpoints still need token validation.
                var valid = metadata is not null && context.Features.Get<IAntiforgeryValidationFeature>() is { } feature
                    ? feature.IsValid
                    : await context.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(context);

                if (!valid)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;

                    return;
                }
            }

            await next(context);
        });
    }
}

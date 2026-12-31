using LaraSharp.Auth.Database.Migrations;
using LaraSharp.Auth.Middleware;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace LaraSharp.Auth.Providers;

internal sealed class AuthServiceProvider<TUser>(BrowserAuthOptions options, Func<IServiceProvider, DbContext> database)
    : Foundation.ServiceProvider where TUser : Authenticatable
{
    public override void Register(Foundation.ApplicationBuilder builder)
    {
        if (options.RegisterMigrations)
        {
            builder.WithMigrations(CreateUsers.Registration);
        }

        var host = builder.NativeBuilder;
        RegisterIdentity(host.Services);
        RegisterCookies(host.Services, host.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always);
    }

    internal void RegisterTokens(Foundation.ApplicationBuilder builder, ApiTokenOptions tokens)
    {
        if (tokens.RegisterMigrations)
        {
            builder.WithMigrations(CreatePersonalAccessTokens.Registration);
        }

        var services = builder.NativeBuilder.Services;
        services.AddSingleton(tokens);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped(provider => new ApiTokens<TUser>(database(provider), tokens,
            provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<IHttpContextAccessor>()));
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, ApiAuthenticationHandler>(ApiIdentity.ApiScheme, null)
            .AddScheme<AuthenticationSchemeOptions, PersonalAccessTokenHandler<TUser>>(ApiIdentity.TokenScheme, null);
    }

    public override void Boot(Application application)
    {
        if (application.NativeApp.Services.GetService<ApiTokenOptions>() is { } tokens)
        {
            StatefulApi.Configure(application.NativeApp, tokens);
        }

        application.NativeApp
            .UseAuthentication()
            .UseAuthorization()
            .UseAntiforgery()
            .UseMiddleware<ValidateCsrfToken>();
    }

    private void RegisterIdentity(IServiceCollection services)
    {
        services.AddSingleton<LoginThrottle>();
        services.AddScoped(provider => new Auth<TUser>(
            provider.GetRequiredService<SignInManager<TUser>>(),
            provider.GetRequiredService<LoginThrottle>()));
        services.AddScoped(provider => new GuestRedirect(options.AuthenticatedPath, provider.GetRequiredService<Auth<TUser>>().Guest));
        services.TryAddScoped<IUserStore<TUser>>(provider => new UserStore<TUser>(database(provider)));

        services.AddIdentityCore<TUser>(identity => identity.User.RequireUniqueEmail = true)
            .AddSignInManager();
        services.AddAuthorization();
    }

    private void RegisterCookies(IServiceCollection services, CookieSecurePolicy secure)
    {
        services.AddAntiforgery(csrf => csrf.Cookie.SecurePolicy = secure);
        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddApplicationCookie()
            .Configure(cookie => AuthCookie<TUser>.Configure(cookie, options, secure));
    }
}

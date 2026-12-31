using LaraSharp.Auth.Database;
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

internal abstract class AuthServiceProvider(Type userType) : Foundation.ServiceProvider
{
    internal AuthModels Models { get; private set; } = new(userType);

    internal void RegisterTokens(Foundation.ApplicationBuilder builder, Action<ApiTokenOptions>? configure)
    {
        if (Models.ApiTokens)
        {
            throw new InvalidOperationException("API tokens have already been registered.");
        }

        var options = ApiTokenOptions.Create(configure);

        if (options.RegisterMigrations)
        {
            builder.WithMigrations(CreatePersonalAccessTokens.Registration);
        }

        RegisterTokenServices(builder.NativeBuilder.Services, options);
        Models = Models with { ApiTokens = true };
    }

    protected abstract void RegisterTokenServices(IServiceCollection services, ApiTokenSettings options);

    public override void Boot(Application application)
    {
        var app = application.NativeApp;

        if (Models.ApiTokens)
        {
            StatefulApi.Configure(app, app.Services.GetRequiredService<ApiTokenSettings>());
        }

        app.UseAuthentication()
            .UseAuthorization()
            .UseAntiforgery()
            .UseMiddleware<ValidateCsrfToken>();
    }
}

internal sealed class AuthServiceProvider<TUser>(BrowserAuthOptions options, Func<IServiceProvider, DbContext> database)
    : AuthServiceProvider(typeof(TUser)) where TUser : Authenticatable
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

    protected override void RegisterTokenServices(IServiceCollection services, ApiTokenSettings tokens)
    {
        services.AddSingleton(tokens);
        services.AddTransient(_ => tokens.CreateOptions());
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped(provider => new ApiTokens<TUser>(database(provider), tokens,
            provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<IHttpContextAccessor>()));
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, ApiAuthenticationHandler>(ApiIdentity.ApiScheme, null)
            .AddScheme<AuthenticationSchemeOptions, PersonalAccessTokenHandler<TUser>>(ApiIdentity.TokenScheme, null);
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

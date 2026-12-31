using System.Reflection;
using LaraSharp.Auth.Access;
using LaraSharp.Auth.Database;
using LaraSharp.Auth.Database.Migrations;
using LaraSharp.Auth.Middleware;
using LaraSharp.Auth.RBAC;
using LaraSharp.Auth.RBAC.Database;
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
    private bool _registeredRBAC;
    internal AuthModels Models { get; private set; } = new(userType);

    internal void RegisterRBAC(Foundation.ApplicationBuilder builder, Action<RBACOptions>? configure)
    {
        if (_registeredRBAC)
        {
            throw new InvalidOperationException("RBAC has already been registered.");
        }

        var options = new RBACOptions();
        configure?.Invoke(options);
        if (options.UseDatabaseStore && options.RegisterMigrations)
        {
            builder.WithMigrations(CreateRBACTables.Registration);
        }

        RegisterRBACServices(builder.NativeBuilder.Services, options with { });
        Models = Models with { RBAC = options.UseDatabaseStore };
        _registeredRBAC = true;
    }

    protected abstract void RegisterRBACServices(IServiceCollection services, RBACOptions options);
    internal abstract void RegisterAuthorization(IServiceCollection services, IEnumerable<Assembly> assemblies);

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

        app.Use(async (context, next) =>
        {
            try
            {
                await next(context);
            }
            catch (AuthorizationException denial) when (!context.Response.HasStarted)
            {
                context.Response.Clear();
                context.Response.StatusCode = denial.StatusCode;
            }
        });
        app.UseAuthentication()
            .UseAuthorization()
            .UseAntiforgery()
            .UseMiddleware<ValidateCsrfToken>();
    }
}

internal sealed class AuthServiceProvider<TUser>(BrowserAuthOptions options, Func<IServiceProvider, DbContext> database)
    : AuthServiceProvider(typeof(TUser)) where TUser : Authenticatable
{
    internal AuthorizationOptions<TUser> Authorization { get; } = new();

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

    internal override void RegisterAuthorization(IServiceCollection services, IEnumerable<Assembly> assemblies)
    {
        foreach (var assembly in assemblies)
        foreach (var policy in assembly.GetCustomAttributes<GeneratedPolicyAttribute>())
        {
            Authorization.AddDiscoveredPolicy(policy.ModelType, policy.PolicyType);
        }

        Authorization.Register(services);
        services.AddScoped(provider => new RequestAccess(
            provider.GetRequiredService<Auth<TUser>>().Check,
            provider.GetRequiredService<IGate<TUser>>,
            provider.GetRequiredService<IRBAC<TUser>>));
    }

    protected override void RegisterRBACServices(IServiceCollection services, RBACOptions options)
    {
        services.AddTransient(_ => options with { });
        if (options.UseDatabaseStore)
        {
            services.TryAddScoped<IRBACStore<TUser>>(provider =>
                new EfRBACStore<TUser>(database(provider), provider.GetRequiredService<IHttpContextAccessor>()));
        }

        services.TryAddScoped<IRBAC<TUser>>(provider => new RoleBasedAccess<TUser>(
            provider.GetRequiredService<IRBACStore<TUser>>(),
            provider.GetRequiredService<Auth<TUser>>().Id,
            provider.GetService<ITenantProvider>()));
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

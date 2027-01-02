using System.Reflection;
using LaraSharp.Auth.Access;
using LaraSharp.Auth.Database;
using LaraSharp.Auth.Database.Migrations;
using LaraSharp.Auth.Middleware;
using LaraSharp.Auth.RBAC;
using LaraSharp.Auth.RBAC.Database;
using LaraSharp.Database.Migrations;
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
    internal AuthModels Models { get; private protected set; } = new(userType);

    internal abstract void RegisterTokens(Foundation.ApplicationBuilder builder, Action<ApiTokenOptions>? configure);
    internal abstract void RegisterRBAC(Foundation.ApplicationBuilder builder, Action<RBACOptions>? configure);
    internal abstract void RegisterAuthorization(IServiceCollection services, IEnumerable<Assembly> assemblies);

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

internal sealed class AuthServiceProvider<TUser>(BrowserAuthOptions browser, Func<IServiceProvider, DbContext> database)
    : AuthServiceProvider(typeof(TUser)) where TUser : Authenticatable
{
    private bool _registeredRBAC;
    private bool _registeredServiceAccountMigration;

    internal AuthorizationOptions<TUser> Authorization { get; } = new();

    public override void Register(Foundation.ApplicationBuilder builder)
    {
        if (browser.RegisterMigrations)
        {
            builder.WithMigrations(CreateUsers.Registration);
        }

        var host = builder.NativeBuilder;
        host.Services.AddExceptionHandler<AuthorizationExceptionHandler>();
        RegisterIdentity(host.Services);
        RegisterCookies(host.Services, host.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always);
    }

    internal override void RegisterAuthorization(IServiceCollection services, IEnumerable<Assembly> assemblies)
    {
        if (Models.ApiTokens || Models.RBAC)
        {
            services.TryAddScoped(provider => new ServiceAccounts(database(provider)));
        }

        foreach (var assembly in assemblies)
        foreach (var policy in assembly.GetCustomAttributes<GeneratedPolicyAttribute>())
        {
            Authorization.AddDiscoveredPolicy(policy.ModelType, policy.PolicyType);
        }

        Authorization.Register(services);
    }

    internal override void RegisterRBAC(Foundation.ApplicationBuilder builder, Action<RBACOptions>? configure)
    {
        if (_registeredRBAC)
        {
            throw new InvalidOperationException("RBAC has already been registered.");
        }

        var options = new RBACOptions();
        configure?.Invoke(options);

        var services = builder.NativeBuilder.Services;

        if (options.UseDatabaseStore)
        {
            if (options.RegisterMigrations)
            {
                RegisterAccountMigrations(builder, CreateRBACTables.Registration);
            }

            var cacheGrants = options.CacheGrantsPerRequest;
            services.TryAddScoped<IRBACStore>(provider =>
                new EfRBACStore(database(provider), provider.GetRequiredService<IHttpContextAccessor>(), cacheGrants));
        }

        services.TryAddScoped<IRBAC>(provider =>
        {
            var auth = provider.GetRequiredService<Auth<TUser>>();

            return new RoleBasedAccess<TUser>(
                provider.GetRequiredService<IRBACStore>(),
                auth.CurrentPrincipalId,
                provider.GetService<ITenantProvider>(),
                permission => auth.CurrentAccessToken()?.Can(permission) ?? true);
        });
        services.TryAddScoped<IAccess>(provider => provider.GetRequiredService<IRBAC>());

        Models = Models with { RBAC = options.UseDatabaseStore };
        _registeredRBAC = true;
    }

    internal override void RegisterTokens(Foundation.ApplicationBuilder builder, Action<ApiTokenOptions>? configure)
    {
        if (Models.ApiTokens)
        {
            throw new InvalidOperationException("API tokens have already been registered.");
        }

        var tokens = ApiTokenOptions.Create(configure);

        if (tokens.RegisterMigrations)
        {
            RegisterAccountMigrations(builder, CreatePersonalAccessTokens.Registration, SupportServiceAccountTokens.Registration,
                AddPersonalAccessTokenCreatedAtIndex.Registration);
        }

        var services = builder.NativeBuilder.Services;
        services.AddSingleton(tokens);
        services.AddTransient(_ => tokens.CreateOptions());
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped(provider => new ApiTokens<TUser>(database(provider), tokens,
            provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<IHttpContextAccessor>()));
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, ApiAuthenticationHandler>(ApiIdentity.ApiScheme, null)
            .AddScheme<AuthenticationSchemeOptions, PersonalAccessTokenHandler<TUser>>(ApiIdentity.TokenScheme, null);

        Models = Models with { ApiTokens = true };
    }

    private void RegisterAccountMigrations(Foundation.ApplicationBuilder builder, params IEnumerable<MigrationRegistration> migrations)
    {
        builder.WithMigrations(_registeredServiceAccountMigration ? migrations : migrations.Prepend(CreateServiceAccounts.Registration));
        _registeredServiceAccountMigration = true;
    }

    private void RegisterIdentity(IServiceCollection services)
    {
        services.AddSingleton<LoginThrottle>();
        services.AddScoped(provider => new Auth<TUser>(
            provider.GetRequiredService<SignInManager<TUser>>(),
            provider.GetRequiredService<LoginThrottle>()));
        services.AddScoped(provider => new RequestIdentity(provider.GetRequiredService<Auth<TUser>>().Check, browser.AuthenticatedPath));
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
            .Configure(cookie => AuthCookie<TUser>.Configure(cookie, browser, secure));
    }
}

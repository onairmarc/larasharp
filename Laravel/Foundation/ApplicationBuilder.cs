using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Laravel.Auth;
using Laravel.Database.Internal;
using Laravel.Database.Migrations;
using Laravel.Database.Models;
using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Laravel.Foundation;

public sealed class ApplicationBuilder(WebApplicationBuilder builder)
{
    private readonly HashSet<Type> _providerTypes = [];
    private readonly List<ServiceProvider?> _providers = [];
    private readonly List<Assembly> _routeAssemblies = [];
    private readonly List<MigrationRegistration> _migrations = [];
    private readonly Dictionary<ServiceDescriptor, string> _routePrefixes = [];
    private bool _buildStarted;
    private Func<IServiceProvider, DbContext>? _database;
    private AuthRegistration _authRegistration;
    private bool _migrateOnStartup;
    private Exception? _providerFailure;
    private int _registeringProviders;

    public WebApplicationBuilder NativeBuilder { get; } = builder;

    private enum AuthRegistration
    {
        Unregistered,
        Registering,
        Registered
    }

    public ApplicationBuilder WithMigrations(MigrationRegistry registrations)
    {
        ThrowIfUnavailable();
        ArgumentNullException.ThrowIfNull(registrations);

        var registry = new MigrationRegistry(_migrations.Concat(registrations));
        _migrations.Clear();
        _migrations.AddRange(registry.Registrations);

        return this;
    }

    public ApplicationBuilder MigrateOnStartup()
    {
        ThrowIfUnavailable();
        _migrateOnStartup = true;
        return this;
    }

    [OverloadResolutionPriority(1)]
    public ApplicationBuilder WithDatabase<TContext>(
        Action<DbContextOptionsBuilder>? configure = null,
        Action<ModelOptions>? models = null) where TContext : DbContext
        => WithDatabase<TContext>(configure, models, null);

    public ApplicationBuilder WithDatabase<TContext>(
        Action<DbContextOptionsBuilder>? configure = null,
        Action<ModelOptions>? models = null,
        string? defaultConnectionString = null) where TContext : DbContext
    {
        ThrowIfUnavailable();

        if (_database is not null || NativeBuilder.Services.Any(service =>
                service.ServiceType == typeof(TContext) || service.ServiceType == typeof(DbContextOptions<TContext>)))
        {
            throw new InvalidOperationException("A database has already been registered.");
        }

        var modelOptions = new ModelOptions();
        models?.Invoke(modelOptions);
        var registries = modelOptions.Freeze();
        var modelList = modelOptions.Models;

        configure ??= DatabaseConfiguration(defaultConnectionString);

        NativeBuilder.Services.AddDbContext<TContext>(options =>
        {
            configure(options);
            var core = options.Options.FindExtension<CoreOptionsExtension>();

            if (core?.InternalServiceProvider is not null)
            {
                throw new InvalidOperationException("WithDatabase does not support UseInternalServiceProvider; let EF Core manage its internal services.");
            }

            var replacements = core?.ReplacedServices;
            var factoryType = replacements?.GetValueOrDefault((typeof(IModelCacheKeyFactory), typeof(ModelCacheKeyFactory)))
                              ?? replacements?.GetValueOrDefault((typeof(IModelCacheKeyFactory), null))
                              ?? typeof(ModelCacheKeyFactory);

            if (replacements?.ContainsKey((typeof(IModelCacheKeyFactory), typeof(ModelCacheKeyFactory))) == true)
            {
                options.ReplaceService<IModelCacheKeyFactory, ModelCacheKeyFactory, ModelRegistryCacheKeyFactory>();
            }

            options.ReplaceService<IModelCacheKeyFactory, ModelRegistryCacheKeyFactory>();
            ((IDbContextOptionsBuilderInfrastructure)options).AddOrUpdateExtension(new ModelRegistryExtension(registries, modelList, factoryType));
        });
        NativeBuilder.Services.TryAddScoped<IDatabaseProvider, MySqlDatabaseProvider>();
        NativeBuilder.Services.AddScoped(provider => new MigrationRunner(
            provider.GetRequiredService<TContext>(), provider.GetRequiredService<MigrationRegistry>(), provider.GetRequiredService<IDatabaseProvider>()));
        _database = provider => provider.GetRequiredService<TContext>();

        return this;
    }

    public ApplicationBuilder WithAuth<TUser>(Action<BrowserAuthOptions>? configure = null) where TUser : Authenticatable
    {
        ThrowIfUnavailable();
        if (_authRegistration != AuthRegistration.Unregistered)
        {
            throw new InvalidOperationException("Browser authentication has already been registered.");
        }

        var database = _database ?? throw new InvalidOperationException("Call WithDatabase before WithAuth.");
        _authRegistration = AuthRegistration.Registering;
        try
        {
            BrowserAuthentication.Register<TUser>(NativeBuilder, database, configure);
            _authRegistration = AuthRegistration.Registered;
        }
        catch
        {
            _authRegistration = AuthRegistration.Unregistered;
            throw;
        }

        return this;
    }

    private Action<DbContextOptionsBuilder> DatabaseConfiguration(string? defaultConnectionString)
    {
        var provider = NativeBuilder.Configuration["Database:Provider"] ?? "sqlite";
        var connectionString = NativeBuilder.Configuration.GetConnectionString("DefaultConnection");
        if (connectionString is null && string.Equals(provider, "sqlite", StringComparison.OrdinalIgnoreCase))
        {
            connectionString = defaultConnectionString;
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:DefaultConnection must be set.");
        }

        if (string.Equals(provider, "sqlite", StringComparison.OrdinalIgnoreCase))
        {
            return options => options.UseSqlite(connectionString);
        }
        if (string.Equals(provider, "mysql", StringComparison.OrdinalIgnoreCase))
        {
            var versionValue = NativeBuilder.Configuration["Database:MySqlServerVersion"] ?? "8.0.0";
            if (!Version.TryParse(versionValue, out var version) || version.Major < 1 || version.Minor < 0)
            {
                throw new InvalidOperationException("Database:MySqlServerVersion must be a valid MySQL version.");
            }

            return options => options.UseMySql(connectionString, new MySqlServerVersion(version));
        }

        throw new InvalidOperationException($"Database:Provider '{provider}' is not supported. Use 'sqlite' or 'mysql'.");
    }

    public ApplicationBuilder WithProvider<TProvider>() where TProvider : ServiceProvider, new()
    {
        ThrowIfUnavailable();
        var type = typeof(TProvider);

        if (_providerTypes.Contains(type))
        {
            throw new InvalidOperationException($"Provider {type.FullName} is already registered.");
        }

        if (typeof(IDisposable).IsAssignableFrom(type) || typeof(IAsyncDisposable).IsAssignableFrom(type))
        {
            throw new InvalidOperationException($"Provider {type.FullName} cannot be disposable.");
        }

        _providerTypes.Add(type);

        var index = _providers.Count;

        _providers.Add(null);
        _registeringProviders++;

        try
        {
            TProvider provider;

            try
            {
                provider = new TProvider();
            }
            catch (Exception error)
            {
                throw FailProvider(type, "construction", error is TargetInvocationException
                {
                    InnerException: Exception inner
                } ? inner : error);
            }

            try
            {
                provider.Register(this);
            }
            catch (Exception error)
            {
                throw FailProvider(type, "registration", error);
            }

            if (_providerFailure is not null)
            {
                throw new InvalidOperationException($"Provider {type.FullName} registration failed.", _providerFailure);
            }

            _providers[index] = provider;

            return this;
        }
        finally
        {
            _registeringProviders--;
        }
    }

    public ApplicationBuilder AddSingleton<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TService>()
        where TService : class
    {
        NativeBuilder.Services.AddSingleton<TService>();

        return this;
    }

    public ApplicationBuilder AddSingleton<TService, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TImplementation>()
        where TService : class
        where TImplementation : class, TService
    {
        NativeBuilder.Services.AddSingleton<TService, TImplementation>();

        return this;
    }

    public ApplicationBuilder AddScoped<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TService>()
        where TService : class
    {
        NativeBuilder.Services.AddScoped<TService>();

        return this;
    }

    public ApplicationBuilder AddScoped<TService, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TImplementation>()
        where TService : class
        where TImplementation : class, TService
    {
        NativeBuilder.Services.AddScoped<TService, TImplementation>();

        return this;
    }

    public ApplicationBuilder AddTransient<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TService>()
        where TService : class
    {
        NativeBuilder.Services.AddTransient<TService>();

        return this;
    }

    public ApplicationBuilder AddTransient<TService, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TImplementation>()
        where TService : class
        where TImplementation : class, TService
    {
        NativeBuilder.Services.AddTransient<TService, TImplementation>();

        return this;
    }

    private InvalidOperationException FailProvider(Type type, string phase, Exception error)
    {
        var failure = new InvalidOperationException($"Provider {type.FullName} {phase} failed.", error);

        _providerFailure ??= failure;

        return failure;
    }

    private void ThrowIfUnavailable()
    {
        if (_providerFailure is not null)
        {
            throw new InvalidOperationException("The application builder has failed provider registration.", _providerFailure);
        }

        if (_buildStarted)
        {
            throw new InvalidOperationException("The application builder has already started building.");
        }
    }

    public ApplicationBuilder WithRoutes<T>(string prefix = "") where T : class, IRouteDefinition
    {
        ArgumentNullException.ThrowIfNull(prefix);

        NativeBuilder.Services.AddRouteDefinition<T>(_routePrefixes, prefix);

        var assembly = typeof(T).Assembly;

        if (!_routeAssemblies.Contains(assembly))
        {
            _routeAssemblies.Add(assembly);
        }

        return this;
    }

    public Task<Application> BuildAsync()
    {
        ThrowIfUnavailable();

        if (_authRegistration == AuthRegistration.Registering)
        {
            throw new InvalidOperationException("Cannot build while browser authentication is registering.");
        }

        if (_registeringProviders > 0)
        {
            throw new InvalidOperationException("Cannot build while a provider is registering.");
        }

        if (_migrateOnStartup && _database is null)
        {
            throw new InvalidOperationException("MigrateOnStartup requires a database configured with WithDatabase.");
        }

        _buildStarted = true;

        return BuildCoreAsync();
    }

    private async Task<Application> BuildCoreAsync()
    {
        NativeBuilder.Services.AddSingleton(new MigrationRegistry(_migrations));

        foreach (var assembly in _routeAssemblies)
        foreach (var registry in assembly.GetCustomAttributes<GeneratedServiceRegistryAttribute>())
        {
            registry.Register(NativeBuilder.Services);
        }

        var app = NativeBuilder.Build();
        var application = new Application(app);

        try
        {
            if (_migrateOnStartup)
            {
                var scope = app.Services.CreateAsyncScope();
                try
                {
                    await scope.ServiceProvider.GetRequiredService<MigrationRunner>().MigrateAsync();
                }
                catch (Exception migrationError)
                {
                    try
                    {
                        await scope.DisposeAsync();
                    }
                    catch (Exception disposalError)
                    {
                        throw new AggregateException(migrationError, disposalError);
                    }

                    throw;
                }

                await scope.DisposeAsync();
            }

            if (_authRegistration == AuthRegistration.Registered)
            {
                BrowserAuthentication.Use(app);
            }

            foreach (var provider in _providers.OfType<ServiceProvider>())
            {
                try
                {
                    provider.Boot(application);
                }
                catch (Exception error)
                {
                    throw new InvalidOperationException($"Provider {provider!.GetType().FullName} boot failed.", error);
                }
            }

            app.MapRouteDefinitions(application.Routes, NativeBuilder.Services, _routePrefixes);
        }
        catch (Exception buildError)
        {
            try
            {
                await app.DisposeAsync();
            }
            catch (Exception disposalError)
            {
                throw new AggregateException(buildError, disposalError);
            }

            throw;
        }

        return application;
    }
}

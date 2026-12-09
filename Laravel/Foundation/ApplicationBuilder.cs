using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using FluentMigrator.Runner;
using Laravel.Database;
using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Foundation;

public sealed class ApplicationBuilder(WebApplicationBuilder builder)
{
    private readonly HashSet<Type> _providerTypes = [];
    private readonly List<ServiceProvider?> _providers = [];
    private readonly List<Assembly> _routeAssemblies = [];
    private readonly Dictionary<ServiceDescriptor, string> _routePrefixes = [];
    private bool _buildStarted;
    private Exception? _providerFailure;
    private int _registeringProviders;
    private bool _databaseRegistered;
    internal bool MigrateOnStartup { get; private set; }

    public WebApplicationBuilder NativeBuilder { get; } = builder;

    public ApplicationBuilder WithDatabase<TContext>(
        Action<DbContextOptionsBuilder>? configure = null,
        Action<IMigrationRunnerBuilder>? configureMigrations = null,
        bool migrateOnStartup = false) where TContext : DbContext
    {
        if (_databaseRegistered ||
            NativeBuilder.Services.Any(service =>
                service.ServiceType == typeof(TContext) ||
                service.ServiceType == typeof(DbContextOptions<TContext>)))
            throw new InvalidOperationException("A database has already been registered.");

        string? defaultConnectionString = null;
        if (configure is null)
        {
            var connectionString = NativeBuilder.Configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("ConnectionStrings:DefaultConnection must be set.");

            defaultConnectionString = connectionString;
            configure = options => options.UseSqlite(connectionString);
        }

        NativeBuilder.Services.AddDbContext<TContext>(configure);
        NativeBuilder.Services.AddSingleton<MigrationCoordinator>();
        if (configureMigrations is not null)
            NativeBuilder.Services.AddFluentMigratorCore().ConfigureRunner(configureMigrations);
        else if (defaultConnectionString is not null)
            NativeBuilder.Services.AddFluentMigratorCore().ConfigureRunner(runner =>
            {
                runner.AddSQLite();
                runner.WithGlobalConnectionString(defaultConnectionString);
            });

        _databaseRegistered = true;
        MigrateOnStartup = migrateOnStartup;
        return this;
    }

    public ApplicationBuilder WithProvider<TProvider>() where TProvider : ServiceProvider, new()
    {
        ThrowIfUnavailable();
        var type = typeof(TProvider);

        if (_providerTypes.Contains(type))
            throw new InvalidOperationException($"Provider {type.FullName} is already registered.");
        if (typeof(IDisposable).IsAssignableFrom(type) || typeof(IAsyncDisposable).IsAssignableFrom(type))
            throw new InvalidOperationException($"Provider {type.FullName} cannot be disposable.");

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
                throw new InvalidOperationException($"Provider {type.FullName} registration failed.", _providerFailure);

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
            throw new InvalidOperationException("The application builder has failed provider registration.", _providerFailure);
        if (_buildStarted)
            throw new InvalidOperationException("The application builder has already started building.");
    }

    public ApplicationBuilder WithRoutes<T>(string prefix = "") where T : class, IRouteDefinition
    {
        ArgumentNullException.ThrowIfNull(prefix);

        NativeBuilder.Services.AddRouteDefinition<T>(_routePrefixes, prefix);

        var assembly = typeof(T).Assembly;

        if (!_routeAssemblies.Contains(assembly))
            _routeAssemblies.Add(assembly);

        return this;
    }

    public Task<Application> BuildAsync()
    {
        ThrowIfUnavailable();
        if (_registeringProviders > 0)
            throw new InvalidOperationException("Cannot build while a provider is registering.");

        _buildStarted = true;

        return BuildCoreAsync();
    }

    private async Task<Application> BuildCoreAsync()
    {
        foreach (var assembly in _routeAssemblies)
            assembly.GetCustomAttribute<GeneratedServiceRegistryAttribute>()?.Register(NativeBuilder.Services);

        var app = NativeBuilder.Build();
        var application = new Application(app);

        try
        {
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
        catch (Exception mappingError)
        {
            try
            {
                await app.DisposeAsync();
            }
            catch (Exception disposalError)
            {
                throw new AggregateException(mappingError, disposalError);
            }

            throw;
        }

        return application;
    }
}

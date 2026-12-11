using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using FluentMigrator.Runner;
using FluentMigrator.Runner.Conventions;
using FluentMigrator.Runner.Initialization;
using FluentMigrator.Runner.VersionTableInfo;
using Laravel.Database;
using Laravel.Database.Internal;
using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
    private Type? _registeringProvider;
    private bool _databaseRegistered;
    private MigrationOptions? _migrationOptions;
    private bool _migrationRunnerRegistered;
    internal bool MigrateOnStartup { get; private set; }

    public WebApplicationBuilder NativeBuilder { get; } = builder;

    public ApplicationBuilder WithDatabase<TContext>(
        Action<DbContextOptionsBuilder>? configure = null,
        Action<MigrationOptions>? configureMigrations = null,
        bool migrateOnStartup = false) where TContext : DbContext
    {
        ThrowIfUnavailable();
        if (_databaseRegistered ||
            NativeBuilder.Services.Any(service =>
                service.ServiceType == typeof(TContext) ||
                service.ServiceType == typeof(DbContextOptions<TContext>)))
            throw new InvalidOperationException("A database has already been registered.");

        var migrationOptions = new MigrationOptions();
        if (configureMigrations is null && _registeringProvider is not null)
            migrationOptions.ScanAssembly(_registeringProvider.Assembly);
        else
            configureMigrations?.Invoke(migrationOptions);
        migrationOptions.Freeze();

        string? defaultConnectionString = null;
        if (configure is null)
        {
            var connectionString = NativeBuilder.Configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("ConnectionStrings:DefaultConnection must be set.");

            defaultConnectionString = connectionString;
            configure = options => options.UseSqlite(connectionString);
        }

        var migrationProvider = migrationOptions.Provider ?? (defaultConnectionString is null ? null : new SqliteMigrationProvider());
        var migrationConnection = migrationOptions.ConnectionString ?? defaultConnectionString;
        if ((migrationOptions.Types.Count != 0 || migrationOptions.Assemblies.Count != 0) && migrationProvider is null)
            throw new InvalidOperationException("An explicit migration provider is required when an EF provider is configured.");

        NativeBuilder.Services.AddDbContext<TContext>(configure);
        NativeBuilder.Services.AddSingleton<MigrationCoordinator>();
        if (migrationProvider is not null && migrationConnection is not null)
        {
            try
            {
                migrationProvider.Configure(NativeBuilder.Services, migrationConnection);
                if (migrationOptions.Tags is { } tags)
                    NativeBuilder.Services.Configure<RunnerOptions>(options =>
                    {
                        options.Tags = tags;
                        options.IncludeUntaggedMigrations = migrationOptions.IncludeUntaggedMigrations;
                    });
                if (migrationOptions.Profile is { } profile)
                    NativeBuilder.Services.Configure<RunnerOptions>(options => options.Profile = profile);
                if (!NativeBuilder.Services.Any(service => service.ServiceType == typeof(IMigrationParameterSyntax)))
                    throw new InvalidOperationException("The migration provider must register an IMigrationParameterSyntax.");
                NativeBuilder.Services.Replace(ServiceDescriptor.Scoped<IVersionTableMetaData, LaravelVersionTableMetaData>());
                _migrationRunnerRegistered = true;
            }
            catch (Exception error)
            {
                _providerFailure ??= error;
                throw;
            }
        }

        _databaseRegistered = true;
        _migrationOptions = migrationOptions;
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
        var outerProvider = _registeringProvider;
        _registeringProvider = type;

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
            _registeringProvider = outerProvider;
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

    public ApplicationBuilder WithPackageMigrations()
    {
        ThrowIfUnavailable();
        return WithPackageMigrations(_registeringProvider ?? throw new InvalidOperationException(
            "WithPackageMigrations() must be called from a package provider's Register method. Use WithPackageMigrations<TProvider>() elsewhere."));
    }

    public ApplicationBuilder WithPackageMigrations<TProvider>() where TProvider : ServiceProvider
    {
        ThrowIfUnavailable();
        return WithPackageMigrations(typeof(TProvider));
    }

    private ApplicationBuilder WithPackageMigrations(Type provider)
    {
        var assembly = provider.Assembly;
        var assemblyTypes = assembly.GetTypes();
        var types = assemblyTypes
            .Where(type => type is { IsAbstract: false, IsVisible: true, ContainsGenericParameters: false } &&
                           typeof(Migration).IsAssignableFrom(type))
            .ToArray();
        if (types.Length == 0)
            throw new InvalidOperationException($"Package {provider.FullName} has no public migrations.");
        var catalogType = assemblyTypes.FirstOrDefault(type =>
            type is { IsAbstract: false, IsInterface: false } && typeof(IMigrationSourceCatalog).IsAssignableFrom(type));
        var catalog = catalogType is null ? null : (IMigrationSourceCatalog)Activator.CreateInstance(catalogType)!;
        var packageId = assembly.GetName().Name?.ToLowerInvariant()
            ?? throw new InvalidOperationException("The package assembly must have a name.");
        NativeBuilder.Services.AddPackageMigrations(packageId, types);
        var names = types.Select(type => type.Name).ToHashSet();
        if (catalog is { Sources.Count: > 0 })
        {
            NativeBuilder.Services.AddPackageMigrationSources(packageId, catalog.Sources
                .Where(source => names.Contains(source.TypeName))
                .Select(source => new Laravel.Database.MigrationSource(source.Version, assembly, source.TypeName, source.Source))
                .ToArray());
        }

        return this;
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
        RegisterOwnedMigrations();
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

    private void RegisterOwnedMigrations()
    {
        if (!_migrationRunnerRegistered || _migrationOptions is not { } options)
            return;

        var packages = NativeBuilder.Services
            .Where(descriptor => descriptor.ServiceType == typeof(MigrationPackageRegistration))
            .Select(descriptor => (MigrationPackageRegistration)descriptor.ImplementationInstance!)
            .ToArray();
        var packageTypes = packages.SelectMany(package => package.MigrationTypes).ToHashSet();
        if (options.Types.Any(packageTypes.Contains))
            throw new InvalidOperationException("A migration cannot be registered as both application and package migration.");

        var selected = options.Types.Concat(options.Assemblies.SelectMany(assembly => assembly.GetTypes())
                .Where(type => typeof(Migration).IsAssignableFrom(type) && !type.IsAbstract && !type.ContainsGenericParameters))
            .Where(type => !packageTypes.Contains(type))
            .Distinct()
            .ToArray();
        var replacements = selected
            .Select(type => (Type: type, Published: type.GetCustomAttributes().OfType<PublishedMigrationAttribute>().SingleOrDefault()))
            .Where(item => item.Published is not null)
            .ToArray();
        var duplicate = replacements.GroupBy(item => item.Published!.PackageMigration).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException($"Package migration {duplicate.Key.FullName} is replaced more than once.");

        var replaced = replacements.Select(item => item.Published!.PackageMigration).ToHashSet();
        var types = selected.Concat(packageTypes.Where(type => !replaced.Contains(type))).Distinct().ToArray();
        var hidden = types.FirstOrDefault(type => !type.IsVisible);
        if (hidden is not null)
            throw new InvalidOperationException($"Migration {hidden.FullName} must be public.");

        foreach (var type in types)
            NativeBuilder.Services.TryAddScoped(type);

        NativeBuilder.Services.AddSingleton(new LaravelMigrationCatalog(Array.AsReadOnly(types), Array.AsReadOnly(packages)));
        NativeBuilder.Services.AddScoped<MigrationFailureTracker>();
        var conventions = NativeBuilder.Services.Last(descriptor => descriptor.ServiceType == typeof(IConventionSet));
        NativeBuilder.Services.Remove(conventions);
        NativeBuilder.Services.Add(ServiceDescriptor.Describe(typeof(IConventionSet), services =>
        {
            var inner = conventions.ImplementationInstance ??
                        conventions.ImplementationFactory?.Invoke(services) ??
                        ActivatorUtilities.CreateInstance(services, conventions.ImplementationType!);

            return new LaravelConventionSet((IConventionSet)inner, conventions.ImplementationInstance is null);
        }, conventions.Lifetime));
        NativeBuilder.Services.Replace(ServiceDescriptor.Scoped<IMigrationInformationLoader, LaravelMigrationInformationLoader>());
        NativeBuilder.Services.Replace(ServiceDescriptor.Scoped<IMaintenanceLoader, LaravelMaintenanceLoader>());
        NativeBuilder.Services.Replace(ServiceDescriptor.Scoped<IProfileLoader, LaravelProfileLoader>());
        NativeBuilder.Services.AddScoped<MigrationIdentityReservations>();
    }
}

using System.Reflection;
using FluentMigrator.Runner;
using Laravel.Database;
using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel;

public sealed class Application : IDisposable, IAsyncDisposable
{
    internal Application(WebApplication nativeApp)
    {
        NativeApp = nativeApp;
        Routes = new Router(nativeApp);
    }

    public WebApplication NativeApp { get; }
    public Router Routes { get; }
    public ValueTask DisposeAsync() => NativeApp.DisposeAsync();
    public void Dispose() => ((IDisposable)NativeApp).Dispose();
    public static ApplicationBuilder Configure(string[] args) => new(WebApplication.CreateBuilder(args));
    public static CommandApplication ConfigureCommands(string[] args, Action<ApplicationBuilder> configure) => new(args, configure);

    public Task RunAsync(string? url = null) => NativeApp.RunAsync(url);
}

public sealed class ApplicationBuilder(WebApplicationBuilder builder)
{
    private readonly List<Assembly> _routeAssemblies = [];
    private readonly Dictionary<ServiceDescriptor, string> _routePrefixes = [];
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
        {
            throw new InvalidOperationException("A database has already been registered.");
        }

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

    public ApplicationBuilder WithRoutes<T>(string prefix = "") where T : class, IRouteDefinition
    {
        ArgumentNullException.ThrowIfNull(prefix);

        NativeBuilder.Services.AddRouteDefinition<T>();

        _routePrefixes.Add(NativeBuilder.Services.Last(), prefix);

        var assembly = typeof(T).Assembly;

        if (!_routeAssemblies.Contains(assembly))
            _routeAssemblies.Add(assembly);

        return this;
    }

    public Application Build()
    {
        foreach (var assembly in _routeAssemblies)
            assembly.GetCustomAttribute<GeneratedServiceRegistryAttribute>()?.Register(NativeBuilder.Services);

        var app = NativeBuilder.Build();
        var application = new Application(app);

        try
        {
            app.MapRouteDefinitions(application.Routes, NativeBuilder.Services, _routePrefixes);
        }
        catch (Exception mappingError)
        {
            try
            {
                ((IDisposable)app).Dispose();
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

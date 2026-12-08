using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using System.Reflection;

namespace Laravel;

public sealed class Application : IDisposable, IAsyncDisposable
{
    public static ApplicationBuilder Configure(string[] args) => new(WebApplication.CreateBuilder(args));

    internal Application(WebApplication nativeApp)
    {
        NativeApp = nativeApp;
        Routes = new ApplicationRoutes(nativeApp);
    }

    public WebApplication NativeApp { get; }
    public ApplicationRoutes Routes { get; }

    public Task RunAsync(string? url = null) => NativeApp.RunAsync(url);
    public void Dispose() => ((IDisposable)NativeApp).Dispose();
    public ValueTask DisposeAsync() => NativeApp.DisposeAsync();
}

public sealed class ApplicationRoutes
{
    private readonly WebApplication _app;

    internal ApplicationRoutes(WebApplication app) => _app = app;

    public MiddlewareGroup Group(string prefix) => new(_app, new PathString(prefix));
}

public sealed class MiddlewareGroup
{
    private readonly WebApplication _app;
    private readonly PathString _prefix;

    internal MiddlewareGroup(WebApplication app, PathString prefix)
    {
        _app = app;
        _prefix = prefix;
    }

    public MiddlewareGroup WithMiddleware<TMiddleware>()
    {
        _app.UseWhen(context => context.Request.Path.StartsWithSegments(_prefix) &&
            !(context.GetEndpoint()?.Metadata.GetOrderedMetadata<ExcludedMiddleware>().Any(item => item.Type == typeof(TMiddleware)) ?? false),
            branch => branch.UseMiddleware<TMiddleware>());

        return this;
    }
}

public sealed class ApplicationBuilder(WebApplicationBuilder builder)
{
    private readonly List<Assembly> _routeAssemblies = [];

    public WebApplicationBuilder NativeBuilder { get; } = builder;

    public ApplicationBuilder WithRoutes<T>() where T : class, IRouteDefinition
    {
        NativeBuilder.Services.AddRouteDefinition<T>();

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

        try
        {
            app.MapRouteDefinitions();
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

        return new Application(app);
    }
}

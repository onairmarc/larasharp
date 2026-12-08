using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace Laravel;

public sealed class Application : IDisposable, IAsyncDisposable
{
    public static ApplicationBuilder Configure(string[] args) => new(WebApplication.CreateBuilder(args));

    internal Application(WebApplication nativeApp)
    {
        NativeApp = nativeApp;
        Routes = new Router(nativeApp);
    }

    public WebApplication NativeApp { get; }
    public Router Routes { get; }

    public Task RunAsync(string? url = null) => NativeApp.RunAsync(url);
    public void Dispose() => ((IDisposable)NativeApp).Dispose();
    public ValueTask DisposeAsync() => NativeApp.DisposeAsync();
}

public sealed class ApplicationBuilder(WebApplicationBuilder builder)
{
    private readonly List<Assembly> _routeAssemblies = [];
    private readonly Dictionary<ServiceDescriptor, string> _routePrefixes = [];

    public WebApplicationBuilder NativeBuilder { get; } = builder;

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

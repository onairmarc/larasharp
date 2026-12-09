using System.Reflection;
using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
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

    public Task RunAsync(string? url = null) => NativeApp.RunAsync(url);
}

public sealed class ApplicationBuilder(WebApplicationBuilder builder)
{
    private readonly List<Assembly> _routeAssemblies = [];
    private readonly Dictionary<ServiceDescriptor, string> _routePrefixes = [];
    private readonly HashSet<Type> _providerTypes = [];
    private readonly List<ServiceProvider?> _providers = [];
    private Exception? _providerFailure;
    private int _registeringProviders;
    private bool _buildStarted;

    public WebApplicationBuilder NativeBuilder { get; } = builder;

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
                throw FailProvider(type, "construction", error is TargetInvocationException invocation && invocation.InnerException is Exception inner
                    ? inner : error);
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
        NativeBuilder.Services.AddRouteDefinition<T>();
        _routePrefixes.Add(NativeBuilder.Services.Last(), prefix);

        var assembly = typeof(T).Assembly;

        if (!_routeAssemblies.Contains(assembly))
            _routeAssemblies.Add(assembly);

        return this;
    }

    public Application Build()
    {
        ThrowIfUnavailable();
        if (_registeringProviders > 0)
            throw new InvalidOperationException("Cannot build while a provider is registering.");
        _buildStarted = true;
        foreach (var assembly in _routeAssemblies)
            assembly.GetCustomAttribute<GeneratedServiceRegistryAttribute>()?.Register(NativeBuilder.Services);

        var app = NativeBuilder.Build();
        var application = new Application(app);

        try
        {
            foreach (var provider in _providers)
            {
                try
                {
                    provider!.Boot(application);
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

[AttributeUsage(AttributeTargets.Assembly)]
public abstract class GeneratedServiceRegistryAttribute : Attribute
{
    public abstract void Register(IServiceCollection services);
}
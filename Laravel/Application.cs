using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using System.Collections.Concurrent;
using System.Collections.Immutable;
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
    private ImmutableList<(PathString Prefix, Type Type)> _excluded = ImmutableList<(PathString, Type)>.Empty;
    private ImmutableList<(PathString Prefix, MiddlewareReplacement Replacement)> _replacements =
        ImmutableList<(PathString, MiddlewareReplacement)>.Empty;

    internal ApplicationRoutes(WebApplication app) => _app = app;

    public MiddlewareGroup Group(string prefix) => new(this, _app, new PathString(prefix));

    internal void Exclude(PathString prefix, Type type) =>
        ImmutableInterlocked.Update(ref _excluded, exclusions => exclusions.Add((prefix, type)));

    internal bool IsExcluded(PathString path, Type type) =>
        Volatile.Read(ref _excluded).Any(exclusion => exclusion.Type == type && path.StartsWithSegments(exclusion.Prefix));

    internal void Replace(PathString prefix, Type before, Type after) =>
        ImmutableInterlocked.Update(ref _replacements, replacements => replacements.Add((prefix, new(before, after))));

    internal Type ResolveMiddleware(HttpContext context, Type type)
    {
        foreach (var (prefix, replacement) in Volatile.Read(ref _replacements))
            if (context.Request.Path.StartsWithSegments(prefix) && replacement.Before == type)
                type = replacement.After;
        foreach (var replacement in context.GetEndpoint()?.Metadata.GetOrderedMetadata<MiddlewareReplacement>() ?? [])
            if (replacement.Before == type)
                type = replacement.After;
        return type;
    }
}

public sealed class MiddlewareGroup
{
    private readonly WebApplication _app;
    private readonly ApplicationRoutes _routes;
    private readonly PathString _prefix;

    internal MiddlewareGroup(ApplicationRoutes routes, WebApplication app, PathString prefix)
    {
        _routes = routes;
        _app = app;
        _prefix = prefix;
    }

    public MiddlewareGroup WithMiddleware<TMiddleware>()
    {
        _app.UseWhen(context => context.Request.Path.StartsWithSegments(_prefix) &&
            !_routes.IsExcluded(context.Request.Path, typeof(TMiddleware)) &&
            !(context.GetEndpoint()?.Metadata.GetOrderedMetadata<ExcludedMiddleware>().Any(item => item.Type == typeof(TMiddleware)) ?? false),
            branch => branch.Use(next =>
            {
                var pipelines = new ConcurrentDictionary<Type, Lazy<RequestDelegate>>();
                RequestDelegate CreatePipeline(Type type)
                {
                    var pipeline = branch.New();
                    pipeline.UseMiddleware(type);
                    pipeline.Run(next);
                    return pipeline.Build();
                }

                pipelines[typeof(TMiddleware)] = new Lazy<RequestDelegate>(() => CreatePipeline(typeof(TMiddleware)));
                var original = pipelines[typeof(TMiddleware)].Value;
                return context =>
                {
                    var type = _routes.ResolveMiddleware(context, typeof(TMiddleware));
                    return (type == typeof(TMiddleware) ? original :
                        pipelines.GetOrAdd(type, key => new Lazy<RequestDelegate>(() => CreatePipeline(key))).Value)(context);
                };
            }));

        return this;
    }

    public MiddlewareGroup WithoutMiddleware<TMiddleware>()
    {
        _routes.Exclude(_prefix, typeof(TMiddleware));
        return this;
    }

    public MiddlewareGroup ReplaceMiddleware<TBefore, TAfter>()
    {
        _routes.Replace(_prefix, typeof(TBefore), typeof(TAfter));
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

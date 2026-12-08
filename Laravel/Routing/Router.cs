using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Laravel.Routing;

public sealed class Router(IEndpointRouteBuilder endpoints)
{
    public RouteGroupBuilder Group(string prefix) => endpoints.MapGroup(prefix);
    public void Group(Action<Router> callback) => new PendingRouteGroup(endpoints).Group(callback);
    public PendingRouteGroup Prefix(string prefix) => new PendingRouteGroup(endpoints).Prefix(prefix);
    public PendingRouteGroup WithMiddleware<TMiddleware>() => new PendingRouteGroup(endpoints).WithMiddleware<TMiddleware>();

    public RouteHandlerBuilder Get(string pattern, Delegate handler) => endpoints.MapGet(pattern, handler);
    public RouteHandlerBuilder Post(string pattern, Delegate handler) => endpoints.MapPost(pattern, handler);
    public RouteHandlerBuilder Put(string pattern, Delegate handler) => endpoints.MapPut(pattern, handler);
    public RouteHandlerBuilder Patch(string pattern, Delegate handler) => endpoints.MapPatch(pattern, handler);
    public RouteHandlerBuilder Delete(string pattern, Delegate handler) => endpoints.MapDelete(pattern, handler);
    public RouteHandlerBuilder Options(string pattern, Delegate handler) => endpoints.MapMethods(pattern, ["OPTIONS"], handler);
    public RouteHandlerBuilder Query(string pattern, Delegate handler) => endpoints.MapMethods(pattern, ["QUERY"], handler);
    public RouteHandlerBuilder Match(IEnumerable<string> methods, string pattern, Delegate handler) => endpoints.MapMethods(pattern, methods, handler);
    public RouteHandlerBuilder Any(string pattern, Delegate handler) => endpoints.Map(pattern, handler);
}

public sealed class PendingRouteGroup
{
    private readonly IEndpointRouteBuilder _endpoints;
    private readonly List<object> _operations = [];
    private string _prefix = "";

    internal PendingRouteGroup(IEndpointRouteBuilder endpoints)
    {
        _endpoints = endpoints;
    }

    public PendingRouteGroup Prefix(string prefix)
    {
        _prefix = prefix;
        return this;
    }

    public PendingRouteGroup WithMiddleware<TMiddleware>()
    {
        _operations.Add(new RouteMiddleware(typeof(TMiddleware)));
        return this;
    }

    public PendingRouteGroup WithoutMiddleware<TMiddleware>()
    {
        _operations.Add(new ExcludedMiddleware(typeof(TMiddleware)));
        return this;
    }

    public PendingRouteGroup ReplaceMiddleware<TBefore, TAfter>()
    {
        _operations.Add(new MiddlewareReplacement(typeof(TBefore), typeof(TAfter)));
        return this;
    }

    public void Group(Action<Router> callback)
    {
        var group = _endpoints.MapGroup(_prefix);

        IEndpointConventionBuilder convention = group;

        var operations = _operations.ToArray();

        convention.Add(endpoint =>
        {
            foreach (var operation in operations)
                endpoint.Metadata.Add(operation);
        });

        convention.Finally(MiddlewareExtensions.BuildPipeline);

        callback(new Router(group));
    }
}
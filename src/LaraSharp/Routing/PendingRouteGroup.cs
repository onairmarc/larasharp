using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace LaraSharp.Routing;

public sealed class PendingRouteGroup
{
    private readonly IEndpointRouteBuilder _endpoints;
    private readonly List<MiddlewareOperation> _middleware = [];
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
        => Add(new RouteMiddleware(typeof(TMiddleware)));

    public PendingRouteGroup WithoutMiddleware<TMiddleware>()
        => Add(new ExcludedMiddleware(typeof(TMiddleware)));

    public PendingRouteGroup ReplaceMiddleware<TBefore, TAfter>()
        => Add(new MiddlewareReplacement(typeof(TBefore), typeof(TAfter)));

    public RouteGroupBuilder Group(Action<Router> callback)
    {
        var group = _endpoints.MapGroup(_prefix).AddMiddleware(_middleware.ToArray());

        callback(new Router(group));

        return group;
    }

    private PendingRouteGroup Add(MiddlewareOperation operation)
    {
        _middleware.Add(operation);

        return this;
    }
}
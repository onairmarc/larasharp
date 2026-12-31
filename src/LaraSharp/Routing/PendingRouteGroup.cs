using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace LaraSharp.Routing;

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

    public RouteGroupBuilder Group(Action<Router> callback)
    {
        var group = _endpoints.MapGroup(_prefix);

        IEndpointConventionBuilder convention = group;

        var operations = _operations.ToArray();

        convention.Add(endpoint =>
        {
            foreach (var operation in operations)
            {
                endpoint.Metadata.Add(operation);
            }
        });

        convention.Finally(MiddlewareExtensions.BuildPipeline);

        callback(new Router(group));

        return group;
    }
}

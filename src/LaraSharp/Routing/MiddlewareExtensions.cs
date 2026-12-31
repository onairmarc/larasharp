using Microsoft.AspNetCore.Builder;

namespace LaraSharp.Routing;

internal sealed record ExcludedMiddleware(Type Type);

internal sealed record RouteMiddleware(Type Type);

internal sealed record MiddlewareReplacement(Type Before, Type After);

internal sealed class MiddlewarePipelineBuilt;

public static class MiddlewareExtensions
{
    public static RouteHandlerBuilder WithMiddleware<TMiddleware>(this RouteHandlerBuilder route)
    {
        route.Add(endpoint => endpoint.Metadata.Add(new RouteMiddleware(typeof(TMiddleware))));
        route.Finally(BuildPipeline);

        return route;
    }

    public static RouteHandlerBuilder WithoutMiddleware<TMiddleware>(this RouteHandlerBuilder route)
    {
        route.Add(endpoint => endpoint.Metadata.Add(new ExcludedMiddleware(typeof(TMiddleware))));

        return route;
    }

    public static RouteHandlerBuilder ReplaceMiddleware<TBefore, TAfter>(this RouteHandlerBuilder route)
    {
        route.Add(endpoint => endpoint.Metadata.Add(new MiddlewareReplacement(typeof(TBefore), typeof(TAfter))));

        return route;
    }

    internal static void BuildPipeline(EndpointBuilder endpoint)
    {
        if (endpoint.Metadata.OfType<MiddlewarePipelineBuilt>().Any())
        {
            return;
        }

        endpoint.Metadata.Add(new MiddlewarePipelineBuilt());

        var pipeline = new ApplicationBuilder(endpoint.ApplicationServices);

        foreach (var middleware in endpoint.Metadata.OfType<RouteMiddleware>())
        {
            var type = middleware.Type;

            foreach (var replacement in endpoint.Metadata.OfType<MiddlewareReplacement>())
            {
                if (replacement.Before == type)
                {
                    type = replacement.After;
                }
            }

            if (endpoint.Metadata.OfType<ExcludedMiddleware>().All(exclusion => exclusion.Type != type))
            {
                pipeline.UseMiddleware(type);
            }
        }

        pipeline.Run(endpoint.RequestDelegate!);
        endpoint.RequestDelegate = pipeline.Build();
    }
}
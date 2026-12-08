using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Laravel.Routing;

internal sealed record ExcludedMiddleware(Type Type);
internal sealed record RouteMiddleware(Type Type);
internal sealed class MiddlewarePipelineBuilt;

public static class MiddlewareExtensions
{
    public static RouteHandlerBuilder WithMiddleware<TMiddleware>(this RouteHandlerBuilder route)
    {
        route.Add(endpoint => endpoint.Metadata.Add(new RouteMiddleware(typeof(TMiddleware))));
        route.Finally(endpoint =>
        {
            if (endpoint.Metadata.OfType<MiddlewarePipelineBuilt>().Any())
                return;

            endpoint.Metadata.Add(new MiddlewarePipelineBuilt());
            var pipeline = new Microsoft.AspNetCore.Builder.ApplicationBuilder(endpoint.ApplicationServices);
            foreach (var middleware in endpoint.Metadata.OfType<RouteMiddleware>())
                pipeline.UseMiddleware(middleware.Type);
            pipeline.Run(endpoint.RequestDelegate!);
            endpoint.RequestDelegate = pipeline.Build();
        });
        return route;
    }

    public static RouteHandlerBuilder WithoutMiddleware<TMiddleware>(this RouteHandlerBuilder route)
    {
        route.Add(endpoint => endpoint.Metadata.Add(new ExcludedMiddleware(typeof(TMiddleware))));
        return route;
    }
}

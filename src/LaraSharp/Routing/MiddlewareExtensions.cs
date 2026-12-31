using Microsoft.AspNetCore.Builder;

namespace LaraSharp.Routing;

internal abstract record MiddlewareOperation;

internal sealed record RouteMiddleware(Type Type) : MiddlewareOperation;

internal sealed record ExcludedMiddleware(Type Type) : MiddlewareOperation;

internal sealed record MiddlewareReplacement(Type Before, Type After) : MiddlewareOperation;

internal sealed class MiddlewarePipelineBuilt;

public static class MiddlewareExtensions
{
    public static RouteHandlerBuilder WithMiddleware<TMiddleware>(this RouteHandlerBuilder route)
        => route.AddMiddleware(new RouteMiddleware(typeof(TMiddleware)));

    public static RouteHandlerBuilder WithoutMiddleware<TMiddleware>(this RouteHandlerBuilder route)
        => route.WithMetadata(new ExcludedMiddleware(typeof(TMiddleware)));

    public static RouteHandlerBuilder ReplaceMiddleware<TBefore, TAfter>(this RouteHandlerBuilder route)
        => route.WithMetadata(new MiddlewareReplacement(typeof(TBefore), typeof(TAfter)));

    internal static TBuilder AddMiddleware<TBuilder>(this TBuilder builder, params MiddlewareOperation[] operations)
        where TBuilder : IEndpointConventionBuilder
    {
        if (operations.Length > 0)
        {
            builder.WithMetadata(operations);
        }

        builder.Finally(BuildPipeline);

        return builder;
    }

    private static void BuildPipeline(EndpointBuilder endpoint)
    {
        if (endpoint.Metadata.OfType<MiddlewarePipelineBuilt>().Any() || !endpoint.Metadata.OfType<RouteMiddleware>().Any())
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
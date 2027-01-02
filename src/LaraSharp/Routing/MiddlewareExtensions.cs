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
        List<Type>? middleware = null;
        Dictionary<Type, Type>? replacements = null;
        HashSet<Type>? exclusions = null;

        for (var index = endpoint.Metadata.Count - 1; index >= 0; index--)
        {
            switch (endpoint.Metadata[index])
            {
                case MiddlewarePipelineBuilt:
                    return;
                case RouteMiddleware route:
                    (middleware ??= []).Add(route.Type);
                    break;
                case MiddlewareReplacement replacement:
                    // Scanning backward lets each rule include the result of all later rules.
                    replacements ??= [];
                    replacements[replacement.Before] = replacements.GetValueOrDefault(replacement.After) ?? replacement.After;
                    break;
                case ExcludedMiddleware exclusion:
                    (exclusions ??= []).Add(exclusion.Type);
                    break;
            }
        }

        if (middleware is null)
        {
            return;
        }

        endpoint.Metadata.Add(new MiddlewarePipelineBuilt());

        var pipeline = new ApplicationBuilder(endpoint.ApplicationServices);

        for (var index = middleware.Count - 1; index >= 0; index--)
        {
            var original = middleware[index];
            var type = replacements?.GetValueOrDefault(original) ?? original;

            if (exclusions?.Contains(type) != true)
            {
                pipeline.UseMiddleware(type);
            }
        }

        pipeline.Run(endpoint.RequestDelegate!);
        endpoint.RequestDelegate = pipeline.Build();
    }
}

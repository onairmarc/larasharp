using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Routing;

public interface IRouteDefinition
{
    void Map(IEndpointRouteBuilder routes);
}

internal static class RouteDefinitionExtensions
{
    internal static IServiceCollection AddRouteDefinition<T>(this IServiceCollection services) where T : class, IRouteDefinition
    {
        if (services.Any(descriptor =>
                descriptor.ServiceType == typeof(IRouteDefinition) && descriptor.ImplementationType == typeof(T)))
        {
            throw new InvalidOperationException($"Route definition {typeof(T).FullName} is already registered.");
        }

        services.AddSingleton<IRouteDefinition, T>();
        return services;
    }

    internal static IEndpointRouteBuilder MapRouteDefinitions(this IEndpointRouteBuilder routes)
    {
        foreach (var definition in routes.ServiceProvider.GetServices<IRouteDefinition>())
        {
            definition.Map(routes);
        }

        return routes;
    }
}

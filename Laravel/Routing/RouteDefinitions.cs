using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Routing;

public interface IRouteDefinition
{
    void Map(Router routes);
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

    internal static void MapRouteDefinitions(this IEndpointRouteBuilder routes)
    {
        var router = new Router(routes);
        foreach (var definition in routes.ServiceProvider.GetServices<IRouteDefinition>())
        {
            definition.Map(router);
        }
    }
}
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

    internal static void MapRouteDefinitions(
        this IEndpointRouteBuilder routes,
        Router router,
        IServiceCollection services,
        IReadOnlyDictionary<ServiceDescriptor, string> prefixes)
    {
        var registrations = services.Where(descriptor => descriptor.ServiceType == typeof(IRouteDefinition) && !descriptor.IsKeyedService).ToArray();
        var index = 0;

        foreach (var definition in routes.ServiceProvider.GetServices<IRouteDefinition>())
        {
            var descriptor = registrations[index++];

            if (prefixes.TryGetValue(descriptor, out var prefix) && prefix.Length > 0)
                router.Prefix(prefix).Group(definition.Map);
            else
                definition.Map(router);
        }
    }
}

using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Routing;

public interface IRouteDefinition
{
    void Map(Router routes);
}

internal static class RouteDefinitionExtensions
{
    internal static void AddRouteDefinition<T>(
        this IServiceCollection services, IDictionary<ServiceDescriptor, string> prefixes, string prefix) where T : class, IRouteDefinition
    {
        if (services.Any(descriptor =>
                descriptor.ServiceType == typeof(IRouteDefinition) && descriptor.ImplementationType == typeof(T)))
        {
            throw new InvalidOperationException($"Route definition {typeof(T).FullName} is already registered.");
        }

        var descriptor = ServiceDescriptor.Singleton<IRouteDefinition, T>();
        services.Add(descriptor);
        prefixes.Add(descriptor, prefix);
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
            {
                router.Prefix(prefix).Group(definition.Map);
            }
            else
            {
                definition.Map(router);
            }
        }
    }
}
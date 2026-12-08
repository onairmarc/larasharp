using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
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

    internal static void MapRouteDefinitions(this IEndpointRouteBuilder routes, Router router)
    {
        foreach (var definition in routes.ServiceProvider.GetServices<IRouteDefinition>())
        {
            definition.Map(router);
        }

        var parts = routes.ServiceProvider.GetRequiredService<ApplicationPartManager>();
        foreach (var assembly in router.Routes.Where(route => route.Controller is not null).Select(route => route.Controller!.Assembly).Distinct())
        {
            if (!parts.ApplicationParts.OfType<AssemblyPart>().Any(part => part.Assembly == assembly))
            {
                parts.ApplicationParts.Add(new AssemblyPart(assembly));
            }
        }

        router.Freeze();
        routes.MapControllers().Finally(endpoint => WrapMiddleware(routes, endpoint));
        foreach (var route in router.Routes.Where(route => route.Handler is not null))
        {
            var endpoint = route.Methods is null
                ? routes.Map("/" + route.Pattern, route.Handler!)
                : routes.MapMethods("/" + route.Pattern, route.Methods, route.Handler!);
            endpoint.WithMetadata(route);
            endpoint.Finally(builder => WrapMiddleware(routes, builder));
            if (route.RouteName is not null)
            {
                endpoint.WithName(route.RouteName);
            }
        }

        Validate(routes, router);
    }

    private static void WrapMiddleware(IEndpointRouteBuilder routes, EndpointBuilder endpoint)
    {
        var registration = endpoint.Metadata.OfType<RouteRegistration>().LastOrDefault();
        if (registration is null || registration.MiddlewarePipeline.Count == 0)
        {
            return;
        }

        var branch = routes.CreateApplicationBuilder();
        foreach (var middleware in registration.MiddlewarePipeline)
        {
            middleware(branch);
        }

        branch.Run(endpoint.RequestDelegate ?? throw new InvalidOperationException("The endpoint has no request delegate."));
        endpoint.RequestDelegate = branch.Build();
    }

    private static void Validate(IEndpointRouteBuilder routes, Router router)
    {
        var descriptors = routes
            .ServiceProvider
            .GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors
            .Items
            .OfType<ControllerActionDescriptor>()
            .ToArray();

        var endpoints = routes.DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>().ToArray();

        foreach (var route in router.Routes)
        {
            var matches = endpoints.Where(endpoint => endpoint.Metadata.GetMetadata<RouteRegistration>() == route).ToArray();
            if (matches.Length != 1)
            {
                throw new InvalidOperationException($"Route '/{route.Pattern}' did not produce exactly one endpoint.");
            }

            var endpoint = matches[0];
            if (endpoint.Metadata.GetOrderedMetadata<RouteRegistration>().Count != 1)
            {
                throw new InvalidOperationException($"Route '/{route.Pattern}' has duplicate registration markers.");
            }

            if (HasAlteredEndpoint(endpoint, route))
            {
                throw new InvalidOperationException($"Route '/{route.Pattern}' was altered by MVC or an endpoint convention.");
            }

            if (route.Method is null)
                continue;

            ValidateDescriptor(route, descriptors);
            var endpointAction = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>();
            if (endpointAction?.MethodInfo != route.Method || endpointAction.ControllerTypeInfo.AsType() != route.Controller)
            {
                throw new InvalidOperationException($"Route '/{route.Pattern}' has an altered controller action.");
            }
        }

        var controllerRouteCount = router.Routes.Count(route => route.Method is not null);
        if (descriptors.Length != controllerRouteCount ||
            endpoints.Count(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is not null) != controllerRouteCount)
        {
            throw new InvalidOperationException("MVC produced unexpected controller actions.");
        }
    }

    private static bool HasAlteredEndpoint(RouteEndpoint endpoint, RouteRegistration route)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
        if (!string.Equals(endpoint.RoutePattern.RawText?.TrimStart('/'), route.Pattern, StringComparison.OrdinalIgnoreCase) ||
            !MethodsMatch(route.Methods, methods) ||
            endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName != route.RouteName)
        {
            return true;
        }

        return endpoint.Order != 0 || endpoint.Metadata.GetMetadata<ISuppressMatchingMetadata>()?.SuppressMatching == true ||
               endpoint.Metadata.GetMetadata<ISuppressLinkGenerationMetadata>()?.SuppressLinkGeneration == true;
    }

    private static void ValidateDescriptor(RouteRegistration route, ControllerActionDescriptor[] descriptors)
    {
        var matching = descriptors.Where(descriptor => descriptor.EndpointMetadata.Contains(route)).ToArray();
        if (matching.Length != 1 || matching[0].MethodInfo != route.Method || matching[0].ControllerTypeInfo.AsType() != route.Controller)
        {
            throw new InvalidOperationException($"Controller action {route.Method} was not discovered or was altered by MVC.");
        }

        var descriptor = matching[0];
        if (descriptor.EndpointMetadata.OfType<RouteRegistration>().Count() != 1)
        {
            throw new InvalidOperationException($"Controller action {route.Method} has duplicate registration markers.");
        }

        if (HasAlteredRoute(descriptor, route))
        {
            throw new InvalidOperationException($"Controller action {route.Method} has an altered route.");
        }

        var constraints = descriptor.ActionConstraints?.OfType<HttpMethodActionConstraint>().ToArray() ?? [];
        if (route.Methods is null ? constraints.Length != 0 : constraints.Length != 1 || !MethodsMatch(route.Methods, constraints[0].HttpMethods))
        {
            throw new InvalidOperationException($"Controller action {route.Method} has altered HTTP methods.");
        }
    }

    private static bool HasAlteredRoute(ControllerActionDescriptor descriptor, RouteRegistration route)
    {
        var routeInfo = descriptor.AttributeRouteInfo;
        if (routeInfo is null ||
            !string.Equals(routeInfo.Template?.TrimStart('/'), route.Pattern, StringComparison.OrdinalIgnoreCase) ||
            routeInfo.Name != route.RouteName)
        {
            return true;
        }

        return routeInfo.Order != 0 ||
               routeInfo.SuppressLinkGeneration ||
               routeInfo.SuppressPathMatching;
    }

    private static bool MethodsMatch(IReadOnlyCollection<string>? expected, IEnumerable<string>? actual)
    {
        return expected is null
            ? actual is null || !actual.Any()
            : actual is not null && actual.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(expected);
    }
}
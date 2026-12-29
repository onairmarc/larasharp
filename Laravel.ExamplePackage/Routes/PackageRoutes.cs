using Laravel.ExamplePackage.Services;
using Laravel.Routing;

namespace Laravel.ExamplePackage.Routes;

public sealed class PackageRoutes : IRouteDefinition
{
    public void Map(Router routes)
        => routes.Get("/hello", (PackageGreeting greeting) => greeting.Message);
}

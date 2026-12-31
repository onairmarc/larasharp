using LaraSharp.ExamplePackage.Services;
using LaraSharp.Routing;

namespace LaraSharp.ExamplePackage.Routes;

public sealed class PackageRoutes : IRouteDefinition
{
    public void Map(Router routes)
        => routes.Get("/hello", (PackageGreeting greeting) => greeting.Message);
}

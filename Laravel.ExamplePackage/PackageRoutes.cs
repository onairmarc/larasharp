using Laravel.Routing;

namespace Laravel.ExamplePackage;

public sealed class PackageRoutes : IRouteDefinition
{
    public void Map(Router routes)
        => routes.Get("/hello", (PackageGreeting greeting) => greeting.Message);
}

public sealed class PackageGreeting
{
    public string Message
        => "Hello from the example package!";
}
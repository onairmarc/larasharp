# LaraSharp

LaraSharp brings Laravel-inspired routing, service providers, authentication, and migrations to ASP.NET Core. The package includes the framework, source
generators, and analyzers.

In an ASP.NET Core web project, register a route definition in `Program.cs`:

```csharp
using LaraSharp;
using LaraSharp.Routing;
using Microsoft.AspNetCore.Builder;

var builder = Application.Configure(args).WithRoutes<WebRoutes>();
var app = await builder.BuildAsync();
await app.RunAsync();

public sealed class WebRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.Get("/", () => "Hello from LaraSharp");
    }
}
```

See the [library guide](https://github.com/onairmarc/larasharp/tree/main/src/LaraSharp) for configuration and examples.

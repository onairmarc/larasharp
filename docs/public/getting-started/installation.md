---
slug: /installation
---

# Installation

- [Meet LaraSharp](#meet-larasharp)
- [Creating an Application](#creating-an-application)
- [Your First Route](#your-first-route)
- [Next Steps](#next-steps)

## Meet LaraSharp

LaraSharp brings Laravel's route files, service providers, and migrations to ASP.NET Core. Let's build a small bookshop. We'll start with a single page
that welcomes visitors. You won't need a database until you're ready to store books.

## Creating an Application

Install the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). Then, create an empty ASP.NET Core application and install LaraSharp:

```sh
dotnet new web -n Bookshop -f net11.0
cd Bookshop
dotnet add package MySqlConnector --version 2.6.1
dotnet add package LaraSharp
```

Why install a database driver now? LaraSharp 0.1.0 brings in an older version of MySqlConnector through its MySQL provider. The explicit reference includes
the [security fix in 2.6.1](https://github.com/advisories/GHSA-473q-m89c-ghf8). You don't need to run a MySQL server for this example.

## Your First Route

Create a `Routes` directory and add `Routes/Web.cs`. A route tells your application how to respond to a request for a particular URL:

```csharp
using LaraSharp.Routing;

namespace Bookshop.Routes;

public sealed class WebRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.Get("/", () => "Welcome to the bookshop!");
    }
}
```

Next, replace the contents of `Program.cs` with the following:

```csharp
using Bookshop.Routes;
using LaraSharp;

var builder = Application.Configure(args)
    .WithRoutes<WebRoutes>();

var app = await builder.BuildAsync();
await app.RunAsync();
```

`WithRoutes<WebRoutes>()` tells LaraSharp which route definition to load. When you build the application, LaraSharp calls `Map` once.
Each time a visitor requests `/`, ASP.NET Core calls the function you passed to `Get`.

### Starting the Development Server

From the `Bookshop` directory, run:

```sh
dotnet run --no-launch-profile -- --urls http://localhost:5180
```

Visit `http://localhost:5180` in your browser. You should see **Welcome to the bookshop!** Press `Ctrl+C` to stop the server.
After changing a route, run the command again to try it.

## Next Steps

Add a [route for each book](../basics/routing.md#route-parameters), change the [shop name](configuration.md), or explore the
[directory structure](structure.md) to see where controllers, models, and providers belong.

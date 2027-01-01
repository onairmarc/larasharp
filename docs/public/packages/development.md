---
slug: /packages
---

# Package Development

- [Creating the Library](#creating-the-library)
- [Defining the Package Route](#defining-the-package-route)
- [Registering the Service and Route](#registering-the-service-and-route)
- [Enabling the Package](#enabling-the-package)

If several bookshops share a staff reading list, you can give each application the same `/picks/featured` endpoint. Put the service and route in a class
library, then let each application enable them with one [service provider](../architecture/service-providers.md).

## Creating the Library

Start with the `Bookshop` application from [Installation](../getting-started/installation.md). From the directory that contains the `Bookshop` folder, create
a class library beside it and reference the library from your application:

```shell
dotnet new classlib -n StaffPicks -f net11.0
dotnet add StaffPicks/StaffPicks.csproj package MySqlConnector --version 2.6.1
dotnet add StaffPicks/StaffPicks.csproj package LaraSharp
dotnet add Bookshop/Bookshop.csproj reference StaffPicks/StaffPicks.csproj
```

Use the same target framework and LaraSharp version in both projects. If you installed LaraSharp from a local feed, use the same feed and version when adding
it to `StaffPicks`.

## Defining the Package Route

Create `StaffPicks/Services/ReadingList.cs` to supply the featured title:

```csharp
namespace StaffPicks.Services;

public sealed class ReadingList
{
    public string Featured => "The Secret Garden";
}
```

Next, create `StaffPicks/Routes/PickRoutes.cs`. Request the reading list as a parameter of your route handler:

```csharp
using LaraSharp.Routing;
using StaffPicks.Services;

namespace StaffPicks.Routes;

public sealed class PickRoutes : IRouteDefinition
{
    public void Map(Router routes)
        => routes.Get("/featured", (ReadingList list) => list.Featured);
}
```

## Registering the Service and Route

Create `StaffPicks/Providers/StaffPicksServiceProvider.cs`:

```csharp
using LaraSharp.Foundation;
using StaffPicks.Routes;
using StaffPicks.Services;

namespace StaffPicks.Providers;

public sealed class StaffPicksServiceProvider : ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
        builder.AddSingleton<ReadingList>()
            .WithRoutes<PickRoutes>(prefix: "/picks");
    }
}
```

The provider registers a shared `ReadingList` instance and groups the package routes under `/picks`. The prefix applies only to `PickRoutes`, so your
application's existing URLs stay the same.

## Enabling the Package

Referencing the library makes its types available to `Bookshop`. To enable the endpoint, import `StaffPicks.Providers` in `Bookshop/Program.cs` and call
`WithProvider` before building the application:

```csharp
using Bookshop.Routes;
using LaraSharp;
using StaffPicks.Providers;

var builder = Application.Configure(args).WithRoutes<WebRoutes>();
builder.WithProvider<StaffPicksServiceProvider>();

var app = await builder.BuildAsync();
await app.RunAsync();
```

Register the provider only once. It already calls `WithRoutes<PickRoutes>()` for you. Registering the same route definition again causes startup to fail.

From the directory containing both projects, start the application:

```shell
dotnet run --project Bookshop/Bookshop.csproj --no-launch-profile -- --urls http://localhost:5000
```

Visit `http://localhost:5000/picks/featured`. You should see `The Secret Garden`. To verify that the application controls which packages run, remove the
`WithProvider` call and restart. The same URL now returns `404 Not Found`.

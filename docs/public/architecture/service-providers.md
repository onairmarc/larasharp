---
slug: /providers
---

# Service Providers

- [Writing a Provider](#writing-a-provider)
- [Registering the Provider](#registering-the-provider)
- [Using the Service](#using-the-service)
- [Booting a Provider](#booting-a-provider)

Suppose several routes in your bookshop need the store's opening hours. A service provider gives you a place to register the service that supplies those hours
and configure how your application uses it. Start with the `Bookshop` application from [Installation](../getting-started/installation.md).

## Writing a Provider

First, create `Services/StoreHours.cs`:

```csharp
namespace Bookshop.Services;

public sealed class StoreHours
{
    public string Schedule => "Monday through Saturday, 9 AM to 6 PM";
}
```

Next, create `Providers/StoreServiceProvider.cs`. Override `Register` to tell LaraSharp how to supply `StoreHours` to your routes:

```csharp
using Bookshop.Services;
using ApplicationBuilder = LaraSharp.Foundation.ApplicationBuilder;
using ServiceProvider = LaraSharp.Foundation.ServiceProvider;

namespace Bookshop.Providers;

public sealed class StoreServiceProvider : ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
        => builder.AddSingleton<StoreHours>();
}
```

The aliases distinguish LaraSharp's types from the types your web project imports automatically. `AddSingleton` lets all requests share one instance of
`StoreHours`. That's safe here because the schedule never changes.

## Registering the Provider

In `Program.cs`, import `Bookshop.Providers` and call `WithProvider` before `BuildAsync`:

```csharp
using Bookshop.Providers;
using Bookshop.Routes;
using LaraSharp;

var builder = Application.Configure(args).WithRoutes<WebRoutes>();
builder.WithProvider<StoreServiceProvider>();

var app = await builder.BuildAsync();
await app.RunAsync();
```

`WithProvider` creates the provider and calls `Register` immediately. Give your provider a public parameterless constructor and register it only once.
LaraSharp rejects duplicate providers and providers that implement `IDisposable` or `IAsyncDisposable`.

## Using the Service

Add `using Bookshop.Services;` to the file that defines `WebRoutes`. Inside `Map(Router routes)`, add this route alongside your existing routes:

```csharp
routes.Get("/hours", (StoreHours hours) => hours.Schedule);
```

Run `dotnet run --no-launch-profile -- --urls http://localhost:5000` from the `Bookshop` directory. Visit `http://localhost:5000/hours`. You'll see
`Monday through Saturday, 9 AM to 6 PM`. ASP.NET Core supplies the registered `StoreHours` instance when it calls your route handler.

## Booting a Provider

Use `Boot` when you need the built application. For example, to include the store hours in a response header on every request, add this method to
`StoreServiceProvider`:

```csharp
public override void Boot(LaraSharp.Application app)
{
    var hours = app.NativeApp.Services.GetRequiredService<StoreHours>();

    app.NativeApp.Use(async (context, next) =>
    {
        context.Response.Headers["X-Store-Hours"] = hours.Schedule;
        await next(context);
    });
}
```

Restart the application and run `curl -i http://localhost:5000/hours`. Look for `X-Store-Hours` above the response body.

During `BuildAsync`, LaraSharp calls `Boot` on each provider in registration order before it maps your route definitions. `Boot` runs once at startup.
The middleware you added with `Use` runs on each request.

To share a provider and its routes across applications, see [Package development](../packages/development.md).

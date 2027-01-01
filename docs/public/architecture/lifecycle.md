---
slug: /lifecycle
---

# Request Lifecycle

- [Application Startup](#application-startup)
- [Handling a Request](#handling-a-request)
- [Returning a Response](#returning-a-response)

## Application Startup

When does your route file run? To find out, replace the body of `Map` in the [bookshop's](../getting-started/installation.md) `Routes/Web.cs`:

```csharp
Console.WriteLine("Mapping the home page");

routes.Get("/", () =>
{
    Console.WriteLine("Serving the home page");
    return "Welcome to the bookshop!";
});
```

Start the application and refresh the home page twice. You'll see the first message once at startup and the second for each visit.

`Program.cs` is the entry point. `Application.Configure(args)` creates the ASP.NET Core builder. Each `WithProvider` call immediately runs the
[service provider's](service-providers.md) `Register` method, so providers can add services before the container is built.

`BuildAsync()` loads generated registrations and builds the host. If you enabled startup migrations, it runs them next. LaraSharp then boots
authentication if configured, boots your providers in order, and calls `Map` on each registered route definition.

## Handling a Request

`RunAsync()` starts the web server. When a request arrives, ASP.NET Core matches the HTTP method and path to an endpoint. Middleware can return a response
early. For example, an unauthenticated visitor may receive a redirect to the login page before your profile handler runs.

For a matched endpoint, [route middleware](../basics/middleware.md) wraps the handler. ASP.NET Core binds route parameters and resolves services from
the request's [service container](container.md) scope. Keep user-specific data there or on `HttpContext`. Route definitions are singletons shared by requests.

## Returning a Response

The home page returns a string, so ASP.NET Core writes a plain text response. If your handler returns an object, ASP.NET Core normally serializes it to JSON.
Control returns through the middleware that called `next`, and ASP.NET Core disposes of the request's scoped services when the request ends.

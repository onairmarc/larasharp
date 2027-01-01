---
slug: /middleware
---

# Middleware

- [Defining Middleware](#defining-middleware)
- [Assigning Middleware to Routes](#assigning-middleware-to-routes)
- [Middleware Groups](#middleware-groups)

## Defining Middleware

Suppose your bookshop's API clients need to know which catalog version they're reading. Instead of adding a header in every handler,
write middleware that sets the header before passing the request along.

In the [Bookshop application](../getting-started/installation.md), create `Http/Middleware/CatalogVersion.cs`:

```csharp
namespace Bookshop.Http.Middleware;

public sealed class CatalogVersion : IMiddleware
{
    public Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        context.Response.Headers["X-Catalog-Version"] = "1";
        return next(context);
    }
}
```

`next(context)` passes control to the next middleware or the route handler. To stop a request early, write a response and return without calling `next`.

## Assigning Middleware to Routes

Add `using Bookshop.Http.Middleware;` to `Routes/Web.cs`. Inside `Map`, attach the middleware to one route:

```csharp
routes.Get("/catalog/version", () => "Current catalog")
    .WithMiddleware<CatalogVersion>();
```

Restart the server and run `curl -i http://localhost:5180/catalog/version`. Look for `X-Catalog-Version: 1` in the response headers.
The home page won't include that header.

LaraSharp generates a scoped registration for `IMiddleware` classes in the assembly selected by `WithRoutes<WebRoutes>()`.
If your middleware lives in a separate library without a registered route definition, call `builder.AddScoped<CatalogVersion>()` before `BuildAsync()`.

## Middleware Groups

To apply the same header to several routes, replace the previous route with a group. Exclude the status check with `WithoutMiddleware`:

```csharp
routes.Prefix("/catalog")
    .WithMiddleware<CatalogVersion>()
    .Group(catalog =>
    {
        catalog.Get("/version", () => "Current catalog");
        catalog.Get("/status", () => "Online")
            .WithoutMiddleware<CatalogVersion>();
    });
```

Compare `/catalog/version` with `/catalog/status` using `curl -i`. Only the first response includes the header. A request to `/catalog/missing`
doesn't run the group middleware either, because it doesn't match a member route.

`ReplaceMiddleware<TBefore, TAfter>()` switches a middleware type for a route. LaraSharp applies exclusions after replacements.
These operations affect route middleware only. Middleware registered on `app.NativeApp` still runs.

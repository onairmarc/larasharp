---
slug: /routing
---

# Routing

## Basic Routing

Let's give visitors a place to browse books. Add this route to the `Map` method in [your application's](../getting-started/installation.md) `Routes/Web.cs`:

```csharp title="Routes/Web.cs"
routes.Get("/books", () => "All books");
```

Visit `/books` to see `All books`. The first argument is the path to match. The second is the handler to call when a `GET` request matches that path.

### Available Router Methods

Use `Get`, `Post`, `Put`, `Patch`, `Delete`, `Options`, or `Query` to match a single HTTP method. To respond to several methods with the same handler,
pass their names to `Match`:

```csharp title="Routes/Web.cs"
routes.Match(["GET", "HEAD"], "/catalog", () => Results.Ok());
```

`Any` accepts every HTTP method. If your handler changes data, restrict it to the methods you intend to support.

### Web and API Routes

To keep a JSON API separate from your web pages, create `Routes/Api.cs`:

```csharp title="Routes/Api.cs"
using LaraSharp.Routing;

namespace Bookshop.Routes;

public sealed class ApiRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.Get("/books", () => new[] { "Persuasion", "Emma" });
    }
}
```

Replace the builder declaration in `Program.cs` with the following:

```csharp title="Program.cs"
var builder = Application.Configure(args)
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>(prefix: "/api");
```

Request `/api/books` to get `["Persuasion","Emma"]`. The `/books` page still returns plain text. Register each route definition once.
The prefix changes the URL only. Choose [middleware](middleware.md) and authentication separately.

## Route Parameters

### Required Parameters

To display a book by its ID, add a parameter between braces in `Routes/Web.cs`. Give the handler parameter the same name:

```csharp title="Routes/Web.cs"
routes.Get("/books/{id:int}", (int id) => $"Book {id}");
```

Visit `/books/42` to see `Book 42`. The `int` constraint tells the router to match only integers. A request to `/books/abc` returns `404 Not Found`
unless another route matches it.

### Optional Parameters

Place `?` after the name and accept a nullable value in the handler:

```csharp title="Routes/Web.cs"
routes.Get("/shelves/{section?}", (string? section) => section ?? "New arrivals");
```

Visit `/shelves` for `New arrivals` or `/shelves/fiction` for `fiction`.

## Named Routes

Give a route a unique name when other parts of your application need to link to it. Replace the `/books/{id:int}` route above and add a redirect:

```csharp title="Routes/Web.cs"
routes.Get("/books/{id:int}", (int id) => $"Book {id}")
    .WithName("books.show");

routes.Get("/featured", () => Results.RedirectToRoute("books.show", new { id = 42 }));
```

Visit `/featured`. Your browser follows the redirect to `/books/42`. If you change the path later, keep the name and the redirect will follow the new path.

## Route Groups

### Route Prefixes

When only a few routes in a file share a prefix, group them inside `Map`:

```csharp title="Routes/Web.cs"
routes.Prefix("/staff").Group(staff =>
{
    staff.Get("/orders", () => "Orders");
    staff.Get("/returns", () => "Returns");
});
```

This creates `/staff/orders` and `/staff/returns`. Both are public. To run code before each handler, attach [middleware to the group](middleware.md#middleware-groups).
For a real staff area, require [authorization](../security/authorization.md).

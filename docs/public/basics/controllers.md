---
slug: /controllers
---

# Controllers

- [Writing Controllers](#writing-controllers)
- [Dependency Injection and Controllers](#dependency-injection-and-controllers)

## Writing Controllers

As you add more [book routes](routing.md), you may want to keep the code that handles them together. Create `Http/Controllers/BookController.cs`:

```csharp
using LaraSharp.Http;

namespace Bookshop.Http.Controllers;

[Controller]
public sealed class BookController
{
    public IResult Show(int id)
    {
        return id == 42
            ? Results.Ok(new { id, title = "Persuasion" })
            : Results.NotFound();
    }
}
```

Add `using Bookshop.Http.Controllers;` to `Routes/Web.cs`. Replace the previous book detail route inside `Map`:

```csharp
routes.Get("/books/{id:int}", (int id, BookController controller) => controller.Show(id))
    .WithName("books.show");
```

Visit `/books/42` to see `{"id":42,"title":"Persuasion"}`. Try `/books/7` to get `404 Not Found`.

`[Controller]` tells LaraSharp to generate a scoped registration for `BookController`. The route still decides which action to call.
This example uses an ASP.NET Core minimal API handler, so you don't need to configure MVC.

## Dependency Injection and Controllers

LaraSharp loads generated registrations from assemblies selected by `WithRoutes`. Here, `WebRoutes` and `BookController` both belong to `Bookshop`.
For a controller in another assembly without a selected route definition, register it with `builder.AddScoped<BookController>()` before `BuildAsync()`.

When the controller needs a database context or another service, request it in the controller's constructor. The
[service container](../architecture/container.md) resolves those dependencies when the route runs.

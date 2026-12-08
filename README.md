# Laravel for C#

A C# framework that brings familiar Laravel concepts to idiomatic .NET and ASP.NET Core.

Laravel is an independent, early-stage C# project. Its name is provisional and does not imply endorsement by Laravel.
It currently provides application bootstrapping and explicit route definitions on ASP.NET Core, not Laravel feature parity.

## Prerequisites

Install the .NET 11 SDK, including the ASP.NET Core shared framework. The pinned packages must be available from the configured NuGet sources.

## Build and test

```sh
dotnet restore Laravel.sln
dotnet build Laravel.sln --no-restore
dotnet test Laravel.Tests/Laravel.Tests.csproj
```

## Register and map routes

In an application's `Program.cs`, configure route classes, build the native ASP.NET Core application, and run it:

```csharp
using Laravel;
using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

var builder = Application.Configure(args)
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>();
builder.NativeBuilder.Services.AddScoped<ExampleMiddleware>();
var app = builder.Build();

await app.RunAsync();

public sealed class WebRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.Get("/", () => "Welcome").Name("home");
    }
}

public sealed class ApiRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.Group("/api", api =>
        {
            api.NamePrefix("api.");
            api.Middleware<ExampleMiddleware>();
            api.Get("/hello", () => "Hello").Name("hello");
            api.Group("/users", users =>
            {
                users.NamePrefix("users.");
                users.GetAction<UsersController, IActionResult>("/{id}", controller => controller.Show(default)).Name("show");
            });
        });
    }
}

[ApiController]
public sealed class UsersController : ControllerBase
{
    public IActionResult Show(int id) => Ok(new { id });
}

public sealed class ExampleMiddleware : IMiddleware
{
    public Task InvokeAsync(HttpContext context, RequestDelegate next) => next(context);
}
```

Each route class fills a role like a Laravel routes file; its name is up to the application. Definitions are singleton
services mapped in registration order during `Build()`. Registering the same definition type twice throws. Use
`builder.NativeBuilder` before `Build()` to configure native services, hosting, or configuration. `Build()` returns the
native `WebApplication`, so middleware and other ASP.NET Core APIs remain available before `RunAsync()`.
ASP.NET Core owns route matching, metadata, constraints, filters, binding, middleware, and authorization.
Laravel owns the MVC action model and exposes only registered actions. MVC binds action arguments; expression placeholders are never executed.
Use `Get`, `Post`, `Put`, `Patch`, `Delete`, `Options`, `Query`, `Match`, or `Any` for delegates; append `Action` for typed controller actions.
`Get` and `GetAction` also accept HEAD;
`Match` accepts exactly its supplied methods, and `Any` is unconstrained. Nested group prefixes and name prefixes compose.
Invalid route registrations fail `Build()`, which disposes the constructed host. The project does not detect arbitrary duplicate HTTP routes.

Register each `IMiddleware` with `NativeBuilder.Services` as scoped or transient, then call `Middleware<T>()` on a route or group. Group middleware applies
even to routes declared earlier. Middleware runs after endpoint selection, in outer-group, inner-group, then route order, and unwinds in reverse. It cannot
replace host middleware needed before routing or authorization. Missing services and middleware or handler exceptions reach the host's request boundary.
Mapping failures dispose the host and preserve any disposal failure alongside the original error.

Stock Minimal APIs can map endpoints directly on the returned host without this library; they do not inherit Laravel route middleware. This project does not ship a CLI, database
integration, or Laravel feature parity. Command-host integration has not been proved.

## Architecture

- [`Laravel/`](Laravel/README.md) contains the framework library and its application and routing APIs.
- `Laravel.Tests/` contains xUnit tests for the library.
- [`Laravel.ExampleApp/`](Laravel.ExampleApp/README.md) is a runnable example of application setup and routes.
- [`Laravel.ExampleApp/AGENTS.md`](Laravel.ExampleApp/AGENTS.md) describes how to maintain the example.
- ASP.NET Core owns the host, routing, and request processing.

The intended framework scope also includes data access, migrations, queues, caching, and module boundaries.

## Further documentation

- [Agent guidance](AGENTS.md)
- [Coding policies](docs/standards/policies.md)
- [Technology stack](docs/standards/technology-stack.md)
- [Glossary](docs/standards/glossary.md)
- [Architecture documentation guidance](docs/standards/decisions/README.md)
- [Planning lifecycle](docs/_planning/README.md)

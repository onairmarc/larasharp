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

In an application's `Program.cs`, configure route classes, build the application, and run it:

```csharp
using Laravel;
using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

var builder = Application.Configure(args)
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>();
builder.NativeBuilder.Services.AddScoped<UsersService>();
var app = builder.Build();

await app.RunAsync();

public sealed class WebRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.Get("/", () => "Welcome").WithName("home");
    }
}

public sealed class ApiRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        var api = routes.Group("/api");
        api.MapGet("/hello", () => "Hello").WithName("api.hello");
        api.MapGroup("/users").MapGet("/{id}", (int id, UsersService users) => users.Show(id))
            .WithName("api.users.show");
    }
}

public sealed class UsersService
{
    public IResult Show(int id) => Results.Ok(new { id });
}
```

Each route class fills a role like a Laravel routes file; its name is up to the application. Definitions are singleton
services mapped in registration order during `Build()`. Registering the same definition type twice throws. Use
`builder.NativeBuilder` before `Build()` to configure native services, hosting, or configuration. `Build()` returns a
`Laravel.Application` wrapper; use `app.NativeApp` to access the native `WebApplication` and its ASP.NET Core APIs.
ASP.NET Core owns route matching, metadata, constraints, filters, binding, middleware, and authorization.
Use `Get`, `Post`, `Put`, `Patch`, `Delete`, `Options`, `Query`, `Match`, or `Any` for handlers. These return native endpoint builders; `Group` returns a native
group builder. Use `WithName`, endpoint filters, host middleware, and native authorization conventions as needed. `Get` follows native GET and HEAD semantics.
The framework package includes a source generator that registers eligible `IMiddleware` classes and classes marked `[Laravel.Controller]` as scoped services.
It applies to assemblies containing a route definition passed to `WithRoutes<T>()`. Explicit concrete registrations take precedence; register other services
with native DI. Configure and map MVC independently, or map native endpoints directly on the returned host.

Use `app.Routes.Group("/api").WithMiddleware<ExampleMiddleware>()` to add native host middleware for requests under `/api`. It uses path-segment prefix matching,
including unmatched paths, and runs at its position in the host pipeline. Register `IMiddleware` explicitly when its assembly has no selected route definition. This
path group is separate from native endpoint groups and does not select endpoints by group membership. Add middleware to an individual route with
`.WithMiddleware<T>()`, or exclude matching path-group middleware with `.WithoutMiddleware<T>()`; import `Laravel.Routing` for these route extensions.
Use `.ReplaceMiddleware<TBefore, TAfter>()` on a path group or route to replace the first type in place with the second.

Typed controller-expression routes and custom domain capture are not provided. Native host constraints do not authorize tenants.
Mapping failures dispose the host and retain a disposal failure alongside the original error. Request failures reach the native host.
This project does not ship a CLI, database integration, or Laravel feature parity. Command-host integration has not been proved.

## Architecture

- [`Laravel/`](Laravel/README.md) contains the framework library and its application and routing APIs.
- [`Laravel.Generators/`](Laravel.Generators/README.md) contains the registration generator and its [agent guidance](Laravel.Generators/AGENTS.md).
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

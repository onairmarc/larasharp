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
    .WithRoutes<ApiRoutes>(prefix: "/api");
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
        routes.Get("/hello", () => "Hello").WithName("api.hello");
        routes.Prefix("/users").Group(users =>
            users.Get("/{id}", (int id, UsersService service) => service.Show(id)).WithName("api.users.show"));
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
The optional `WithRoutes<T>(prefix: "/api")` argument mounts only that registration under a native route group. It defaults to `""`; direct DI registrations are
unprefixed. The prefix is explicit startup configuration, is not hot-reloaded, and does not imply API middleware, statelessness, or authentication.
Use `Get`, `Post`, `Put`, `Patch`, `Delete`, `Options`, `Query`, `Match`, or `Any` for handlers. These return native endpoint builders; `Group` returns a native
group builder when passed a string; callback groups use `Prefix` and `Group`. Use `WithName`, endpoint filters, host middleware, and native authorization conventions
as needed. `Get` follows native GET and HEAD semantics.
The framework package includes a source generator that registers eligible `IMiddleware` classes and classes marked `[Laravel.Controller]` as scoped services.
It applies to assemblies containing a route definition passed to `WithRoutes<T>()`. Explicit concrete registrations take precedence; register other services
with native DI. Configure and map MVC independently, or map native endpoints directly on the returned host.

Use `routes.Prefix("/api").WithMiddleware<ExampleMiddleware>().Group(api => { ... })` to apply middleware to endpoints mapped inside the callback. Nested groups inherit
the stack; unrelated endpoints with the same prefix, unmatched requests, and method mismatches do not run it. Migrate old prefix-wide groups by moving their routes
into the callback. Configure `app.NativeApp` host middleware instead when middleware must also run on 404s, 405s, or unrelated endpoints.
Register `IMiddleware` explicitly when its assembly has no selected route definition. Route and group `.WithoutMiddleware<T>()` remove matching entries after
`.ReplaceMiddleware<TBefore, TAfter>()` operations. These operations don't affect host middleware. Native authorization can run before endpoint middleware, so
endpoint middleware must not be relied on to establish identity for native authorization. Typed handlers can receive controllers through native DI.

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

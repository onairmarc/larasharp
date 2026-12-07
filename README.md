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
using Microsoft.AspNetCore.Routing;

var app = Application.Configure(args)
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>()
    .Build();

await app.RunAsync();

public sealed class WebRoutes : IRouteDefinition
{
    public void Map(IEndpointRouteBuilder routes)
    {
        routes.MapGet("/", () => "Welcome").WithName("home");
    }
}

public sealed class ApiRoutes : IRouteDefinition
{
    public void Map(IEndpointRouteBuilder routes)
    {
        routes.MapGroup("/api").MapGet("/hello", () => "Hello").WithName("hello");
    }
}
```

Each route class fills a role like a Laravel routes file; its name is up to the application. Definitions are singleton
services mapped in registration order during `Build()`. Registering the same definition type twice throws. Use
`builder.NativeBuilder` before `Build()` to configure native services, hosting, or configuration. `Build()` returns the
native `WebApplication`, so middleware and other ASP.NET Core APIs remain available before `RunAsync()`.
ASP.NET Core owns route matching, groups, metadata, constraints, filters, binding, middleware, and authorization.
The project does not detect arbitrary duplicate HTTP routes.

Stock Minimal APIs can map endpoints directly without this library. Route definitions add explicit grouping and registration
of endpoint setup while retaining the native APIs. This project does not ship a CLI, database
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

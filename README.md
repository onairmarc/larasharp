# LaraSharp, The Laravel Framework for C#

<p align="center">
<a href="https://github.com/onairmarc/larasharp/actions/workflows/ci-framework.yml">
    <img src="https://github.com/onairmarc/larasharp/actions/workflows/ci-framework.yml/badge.svg" alt="CI status">
</a>
<a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT license"></a>
</p>

## About LaraSharp

LaraSharp brings familiar Laravel concepts to idiomatic C# and ASP.NET Core. It aims to make application setup and routing expressive while keeping the native
ASP.NET Core host and its APIs available.

Today, the framework includes:

- Application bootstrapping around the native ASP.NET Core host.
- Explicit route definitions with route groups and endpoint middleware.
- [Browser authentication](src/LaraSharp/README.md#browser-authentication) with ASP.NET Core Identity and a LaraSharp EF user store.
- Generated scoped registrations for eligible middleware and marked controllers.
- Explicit application and package migrations with Laravel-inspired schema operations and EF provider execution.
- Access to native dependency injection, routing, authorization, and middleware.

This is an independent, early-stage project, not officially endorsed by Laravel.

## Getting started

Install the [.NET SDK listed in the technology stack](docs/standards/technology-stack.md), including the ASP.NET Core shared framework. The pinned packages must
be available from the configured NuGet sources. Application and package service providers are selected explicitly with `WithProvider<T>()`; installing a package
alone does not register it. Automatic provider discovery is not implemented. See the [library guide](src/LaraSharp/README.md) for ordering, ownership, and
failure recovery.

Run the example application from the repository root:

```sh
dotnet run --project src/LaraSharp.ExampleApp
```

Visit `http://localhost:5180`, `http://localhost:5180/api/hello`, or `http://localhost:5180/api/users/42`. See the
[example app](src/LaraSharp.ExampleApp/README.md) for more details.

Applications and explicitly selected packages register named migrations. The scoped runner applies them when called or when the host opts in to startup
migrations, using one shared `migrations` history. The built-in database provider supports Pomelo MySQL and can be replaced by a consumer implementation. A
provider mismatch fails before database work. Rollback reverses the latest batch. MySQL DDL can commit partially; inspect the schema and history before
retrying. SQLite remains supported outside this runner. See the [library guide](src/LaraSharp/README.md#migrations) for usage and provider limits.

## Register and map routes

In an application's `Program.cs`, configure route classes, build the application, and run it:

```csharp
using LaraSharp;
using LaraSharp.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

var builder = Application.Configure(args)
    .WithRoutes<WebRoutes>()
    .WithRoutes<ApiRoutes>(prefix: "/api");
builder.NativeBuilder.Services.AddScoped<UsersService>();
var app = await builder.BuildAsync();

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

Route definitions are mapped in registration order when the application builds. The `/api` prefix mounts `ApiRoutes` under a native route group; it does not
configure authentication or middleware. Use `builder.NativeBuilder` to configure the host before building and `app.NativeApp` to access the native application.
ASP.NET Core owns route matching, binding, authorization, and request processing.

`BuildAsync()` and asynchronous disposal replace the former `Build()` and `Dispose()` wrapper APIs. When not calling `RunAsync()`, own the wrapper with
`await using var app = await builder.BuildAsync();`. The native run loop disposes the host once entered, including on startup failure. If URL setup throws
synchronously before the run loop starts, the caller must dispose the wrapper with `await app.DisposeAsync()`.

## Architecture

The solution and shared build files live at the repository root. `src/` contains the framework, examples, and GitHub tooling. `tests/` contains both test
projects. Documentation lives in `docs/`, and `site/` is reserved for the marketing website.

The `LaraSharp` package includes `LaraSharp.dll`, two Roslyn extensions (`LaraSharp.Generators.dll` and `LaraSharp.Analyzers.dll`), and
`buildTransitive/LaraSharp.props`. The host chooses logging providers through `Microsoft.Extensions.Logging`.

- [Framework library](src/LaraSharp/README.md): application setup, routes, middleware, model registries, and migrations.
- [Example app](src/LaraSharp.ExampleApp/README.md): a runnable application and its endpoints.
- [Example package](src/LaraSharp.ExamplePackage/README.md): a provider that registers package services and routes.
- [Source generators](src/LaraSharp.Generators/README.md): service and model registries and duplicate middleware diagnostics.
- [Analyzers](src/LaraSharp.Analyzers/README.md): compile-time style diagnostics.
- [GitHub tooling](src/LaraSharp.Tools/README.md): isolated CI issue triage.

## Further documentation

- [Agent guidance](AGENTS.md) and [coding standards](docs/standards/policies.md): commands and policies for contributors.
- [Structured logging](docs/standards/policies/structured-logging.md): writing and investigating events.
- [Module isolation](docs/standards/policies/module-isolation.md): service ownership and published contracts.
- [Planning lifecycle](docs/_planning/README.md) and [decision guide](docs/standards/decisions/README.md): where to document design choices.
- [Technology stack](docs/standards/technology-stack.md): framework targets and tooling.
- [Glossary](docs/standards/glossary.md): project terminology.

## Contributing

Branch from `main` and submit a pull request. The build runs the compiler and [static analysis](docs/standards/policies/static-analysis.md). CI owns
[formatting](docs/standards/policies/formatter-authority.md). Never run `dotnet format LaraSharp.sln` locally, even in check mode.

The MySQL integration tests automatically create or start the `larasharp-test-mysql` Docker container and wait for it to accept connections. Start Docker, then
build and test:

```sh
dotnet restore LaraSharp.sln
dotnet build LaraSharp.sln --no-restore
dotnet test tests/LaraSharp.Tests/LaraSharp.Tests.csproj
dotnet test tests/LaraSharp.Tools.Tests/LaraSharp.Tools.Tests.csproj
```

The container remains available for later runs. To use another server instead, set `LARAVEL_TEST_MYSQL` to its connection string before running the tests. Tests
create and drop databases, so use only a disposable server with an account that can create and drop databases. The RBAC concurrency tests also need `SELECT` on
`performance_schema.data_lock_waits` and `performance_schema.threads` to verify lock waits. When finished with the local container, remove it with
`docker rm -f larasharp-test-mysql`.

## License

LaraSharp is open-source software licensed under the [MIT license](LICENSE).

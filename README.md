# LaraSharp, The Laravel Framework for C#

<p align="center">
<a href="https://github.com/onairmarc/larasharp/actions/workflows/ci.yml"><img src="https://github.com/onairmarc/larasharp/actions/workflows/ci.yml/badge.svg" alt="CI status"></a>
<a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT license"></a>
</p>

## About LaraSharp

LaraSharp brings familiar Laravel concepts to idiomatic C# and ASP.NET Core. It aims to make application setup and routing expressive while keeping the native
ASP.NET Core host and its APIs available.

Today, the framework includes:

- Application bootstrapping around the native ASP.NET Core host.
- Explicit route definitions with route groups and endpoint middleware.
- Generated scoped registrations for eligible middleware and marked controllers.
- EF Core migrations with Laravel-inspired table creation and native EF operations.
- Access to native dependency injection, routing, authorization, and middleware.

This is an independent, early-stage project, not officially endorsed by Laravel.

## Getting started

Install the .NET 11 SDK, including the ASP.NET Core shared framework. The pinned packages must be available from the configured NuGet sources.
Application and package service providers are selected explicitly with `WithProvider<T>()`; installing a package alone does not register it. Automatic
provider discovery is not implemented. See the [library guide](Laravel/README.md) for ordering, ownership, and failure recovery.

Run the example application from the repository root:

```sh
dotnet run --project Laravel.ExampleApp
```

Visit `http://localhost:5180`, `http://localhost:5180/api/hello`, or `http://localhost:5180/api/users/42`. See the
[example app](Laravel.ExampleApp/README.md) for more details.

Applications own EF migration sets and snapshots; use separate sets when provider models differ. The
[example tooling guide](Laravel.ExampleApp/README.md#ef-migration-tooling) covers local EF commands and native bundles. SQLite rebuilds may need generated target
models in both directions. After failed DDL, inspect the actual schema and EF history before recovery; providers do not all roll back DDL transactionally.
The [library guide](Laravel/README.md#migrations) describes the tested SQLite and MySQL behavior and timestamp limits.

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

`BuildAsync()` and asynchronous disposal replace the former `Build()` and `Dispose()` wrapper APIs. When not calling `RunAsync()`, own the
wrapper with `await using var app = await builder.BuildAsync();`. The native run loop disposes the host once entered, including on startup
failure. If URL setup throws synchronously before the run loop starts, the caller must dispose the wrapper with `await app.DisposeAsync()`.

## Documentation

- [Framework library](Laravel/README.md): application setup, routes, middleware, model registries, and migrations.
- [Example app](Laravel.ExampleApp/README.md): a runnable application and its endpoints.
- [Example package](Laravel.ExamplePackage/README.md): a provider that registers package services and routes.
- [Source generator](Laravel.Generators/README.md): generated service registrations.
- [Technology stack](docs/standards/technology-stack.md): framework targets and tooling.
- [Glossary](docs/standards/glossary.md): project terminology.

## Contributing

Thank you for considering a contribution. Read the [agent guidance](AGENTS.md) and [coding policies](docs/standards/policies.md) for project conventions.
The test suite needs a disposable MySQL 8 server. With Docker running, start one and wait until it reports healthy:

```sh
docker run -d --name larasharp-test-mysql -e MYSQL_ROOT_PASSWORD=test-only -p 127.0.0.1:33067:3306 \
  --health-cmd='mysqladmin ping -h localhost -ptest-only' --health-interval=10s --health-timeout=5s --health-retries=12 mysql:8.0
docker inspect --format '{{.State.Health.Status}}' larasharp-test-mysql
```

Repeat the inspect command until it prints `healthy`. The tests create and drop their own databases, so use only a disposable server with an account that can
create and drop databases. In the same shell, configure the connection, then build and test:

```sh
export LARAVEL_TEST_MYSQL='Server=127.0.0.1;Port=33067;User ID=root;Password=test-only;Pooling=false'
dotnet restore Laravel.sln
dotnet build Laravel.sln --no-restore
dotnet test Laravel.Tests/Laravel.Tests.csproj
```

When finished, remove the disposable server with `docker rm -f larasharp-test-mysql`.

## License

LaraSharp is open-source software licensed under the [MIT license](LICENSE).

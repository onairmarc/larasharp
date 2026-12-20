# Example app

This small ASP.NET Core application exercises the application builder, native route groups, and generated service registrations. `Program.cs` explicitly selects
`ExampleServiceProvider`, which registers the greeting used by `/api/hello`. Installing a package alone does not register its provider, and automatic provider
discovery is not implemented. See the [library guide](../Laravel/README.md) for lifecycle and ordering rules. It also selects `ExamplePackageServiceProvider`
from the separate [example package](../Laravel.ExamplePackage/README.md). That provider registers its own service and the `/example-package/hello` route; the
app does not register the package's route directly. The bootstrap awaits `builder.BuildAsync()` and then calls `app.RunAsync()`. The native run loop disposes
the host once entered, including on startup failure. A synchronous URL setup failure before the run loop starts leaves disposal to the caller. Code that builds
without running the app can use `await using var app = await builder.BuildAsync();` and access native APIs through `app.NativeApp`.

From the repository root, run:

```sh
dotnet run --project Laravel.ExampleApp
```

The `Laravel.ExampleApp` launch profile starts the app at `http://localhost:5180` in the Development environment. Select the profile in an IDE or run the
command above. Open the home page, visit `http://localhost:5180/api/hello`, or visit `http://localhost:5180/api/users/42` for the service response. For database
setup, select the application and package model registries explicitly with `WithDatabase`; use the same selections for EF design-time tooling and runtime.
`ExampleApplication` registers application migrations and selects the package provider, which registers package migrations. Startup does not apply them.

### Explicit migrations

The default example context uses SQLite for the running app; the LaraSharp migration runner supports Pomelo MySQL only and rejects SQLite before database work.
With the Pomelo provider installed, use a separate explicit operation with a MySQL connection:

```csharp
using Laravel.Database.Migrations;
using Laravel.ExampleApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

var builder = ExampleApplication.Configure(args,
    options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))));
await using var app = await builder.BuildAsync();
await using var scope = app.NativeApp.Services.CreateAsyncScope();
var runner = scope.ServiceProvider.GetRequiredService<MigrationRunner>();
var applied = await runner.MigrateAsync(cancellationToken);
// Call separately when rolling back the latest batch:
var reversed = await runner.RollbackAsync(cancellationToken);
```

The app and selected package share the `migrations` table. Entries have stable names and batch numbers; pending entries run in ordinal name order and rollback
reverses the latest batch in recorded order. MySQL DDL can commit partially. After a failure, inspect the schema and LaraSharp history before recovery or retry.
Native EF migrations and SQLite behavior remain separate; see the [library guide](../Laravel/README.md#migrations).

The bootstrap mounts `ApiRoutes` with `WithRoutes<ApiRoutes>(prefix: "/api")`; its routes use relative paths. The prefix defaults to `""`, is explicit startup
configuration, and is not hot-reloaded. It does not imply API middleware, statelessness, or authentication. Its callback group's explicitly configured
middleware runs only on selected group members, not unrelated routes, 404s, or 405s. Move routes into a callback when migrating from prefix-wide middleware; use
the native host pipeline when all requests under a path need middleware. Native authorization can run before endpoint middleware, so endpoint middleware cannot
establish identity for native authorization. The example chains four middleware types in registration order. The analyzer generates scoped registrations for
those types and the `[Laravel.Http.Controller]`-marked `UsersController`. The app selects their assembly through `WithRoutes<ApiRoutes>(prefix: "/api")`. The
handler receives the service and route parameter through native binding. Middleware and handler failures reach the ASP.NET Core request boundary.

# Example app

This small ASP.NET Core application exercises the application builder, native route groups, and generated service registrations.
`Program.cs` explicitly selects `ExampleServiceProvider`, which registers the greeting used by `/api/hello`. Installing a package alone does not register
its provider, and automatic provider discovery is not implemented. See the [library guide](../Laravel/README.md) for lifecycle and ordering rules.
It also selects `ExamplePackageServiceProvider` from the separate [example package](../Laravel.ExamplePackage/README.md). That provider registers its
own service and the `/example-package/hello` route; the app does not register the package's route directly.
The bootstrap awaits `builder.BuildAsync()` and then calls `app.RunAsync()`. The native run loop disposes the host once entered, including on
startup failure. A synchronous URL setup failure before the run loop starts leaves disposal to the caller. Code that builds without running
the app can use `await using var app = await builder.BuildAsync();` and access native APIs through `app.NativeApp`.

From the repository root, run:

```sh
dotnet run --project Laravel.ExampleApp
```

The `Laravel.ExampleApp` launch profile starts the app at `http://localhost:5180` in the Development environment. Select the profile in an IDE or run the command
above. Open the home page, visit `http://localhost:5180/api/hello`, or visit `http://localhost:5180/api/users/42` for the service response.
For database setup, select the application and package model registries explicitly with `WithDatabase`; use the same selections for EF design-time tooling and
runtime. EF owns migration discovery, history, and execution. See the [library guide](../Laravel/README.md) for migration and provider behavior.
The example mixes LaraSharp schema operations and native EF migrations. Existing-table changes use explicit indexes and foreign keys; generated designer metadata
and the snapshot remain EF-owned. SQLite constraint changes may rebuild a table and require the table in the appropriate generated target model in both directions.
After failed DDL, inspect the schema and EF history before recovery because the provider may have applied part of the change.

### EF migration tooling

The example uses SQLite and selects both generated model registries at runtime and design time. From the repository root, restore the local EF 9.0.21 tool
and run the native commands below. Replace the database path with a new disposable path; `database update` applies migrations to that file.

```sh
dotnet tool restore
dotnet ef migrations list --project Laravel.ExampleApp --context ExampleDbContext --no-connect
dotnet ef database update --project Laravel.ExampleApp --context ExampleDbContext --connection "Data Source=/path/to/disposable.db"
dotnet ef migrations script --project Laravel.ExampleApp --context ExampleDbContext
dotnet ef migrations add ToolingProbe --project Laravel.ExampleApp --context ExampleDbContext
dotnet ef migrations remove --project Laravel.ExampleApp --context ExampleDbContext
```

Remove only an unapplied probe; don't use `--force` against an applied migration. Review generated migration and designer files and keep the snapshot.
For deployment, EF also supports native migration bundles via `dotnet ef migrations bundle`; review the generated SQL and provider behavior before applying changes.
Use separate application-owned migration sets and snapshots for providers whose models differ.

The bootstrap mounts `ApiRoutes` with `WithRoutes<ApiRoutes>(prefix: "/api")`; its routes use relative paths. The prefix defaults to `""`, is explicit startup
configuration, and is not hot-reloaded. It does not imply API middleware, statelessness, or authentication. Its callback group's explicitly configured middleware
runs only on selected group members, not unrelated routes, 404s, or 405s.
Move routes into a callback when migrating from prefix-wide middleware; use the native host pipeline when all requests under a path need middleware.
Native authorization can run before endpoint middleware, so endpoint middleware cannot establish identity for native authorization.
The example chains four middleware types in registration order. The analyzer generates scoped registrations for those types and the
`[Laravel.Http.Controller]`-marked `UsersController`. The app selects their assembly
through `WithRoutes<ApiRoutes>(prefix: "/api")`. The handler receives the service and route parameter through native binding. Middleware and handler failures reach the
ASP.NET
Core request boundary.

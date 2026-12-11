# Example app

This small ASP.NET Core application exercises the application builder, native route groups, and generated service registrations.
`Program.cs` explicitly selects `ExampleServiceProvider`, which registers the greeting used by `/api/hello`. Installing a package alone does not register
its provider, and automatic provider discovery is not implemented. See the [library guide](../Laravel/README.md) for lifecycle and ordering rules.
It also selects `ExamplePackageServiceProvider` from the separate [example package](../Laravel.ExamplePackage/README.md). That provider registers its
own service and the `/example-package/hello` route; the app does not register the package's route directly.
The bootstrap uses `Application.RunAsync(args, configure)` to select command or web mode before building the host. The application provider registers the SQLite context
and selects the assembly containing the owned migration. Code that builds without running the app can use `await using var app = await builder.BuildAsync();`
and access native APIs through `app.NativeApp`.

From the repository root, run:

```sh
dotnet run --project Laravel.ExampleApp
```

The `Laravel.ExampleApp` launch profile starts the app at `http://localhost:5180` in the Development environment. Select the profile in an IDE or run the command
above. Open the home page, visit `http://localhost:5180/api/hello`, or visit `http://localhost:5180/api/users/42` for the service response.
The app uses a local SQLite database at `example.db`. Registration doesn't run migrations. Apply them or roll back one migration without starting the server:

```sh
dotnet run --project Laravel.ExampleApp -- migrate
dotnet run --project Laravel.ExampleApp -- migrate:rollback
```

Publish the opted-in example package migration with
`dotnet run --project Laravel.ExampleApp -- migrate:publish --package laravel.examplepackage --project Laravel.ExampleApp`. Rebuild before running `migrate`.
Publication does not run the migration or call provider `Boot`. Inspect created paths after a failure and remove unwanted partial files manually before retrying.
Do not alter applied migration effects; add a new migration and verify the published `Down` against the deployed schema before rollback.

Pass native configuration after an application-level separator, for example
`dotnet run --project Laravel.ExampleApp -- migrate -- --environment Development`. Override `ConnectionStrings:DefaultConnection` with native configuration.
Only arguments after the first separator reach a command host. To set host options in every mode, pass `ApplicationOptions` to `Application.RunAsync`.
Explicit settings control the native host environment, while native application configuration can contain conflicting command-line values.
Replace `Application.Configure(args, configure).RunAsync()` or `Application.ConfigureCommands(args, configure).RunAsync()` with the static call.
The public `CommandApplication` and its `Error` property are removed; use the returned exit code and existing error output.
The coordinator stores numeric FluentMigrator history in `migrations` and retains identities in `migration_identities`, even after rollback. After a failure,
stop writers and runners, back up the database, compare the applied versions and reservations with deployed declarations, and restore missing declarations.
Use a verified SQLite-specific reconciliation procedure before retrying; don't delete history or reservations to bypass a conflict.
This history is not Laravel PHP history, and existing `VersionInfo` data is not migrated. To convert native declarations, use Laravel-owned migration
declarations and select them with `configureMigrations` as shown in the [library guide](../Laravel/README.md). The selected provider's `Register` runs immediately;
`Boot` runs after host build and before migration commands or opted-in startup migrations. External database adapters must verify their own operations and transaction
guarantees; only SQLite is live-tested here.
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

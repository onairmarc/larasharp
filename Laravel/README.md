# Laravel library

The library provides Laravel-inspired application setup while retaining native ASP.NET Core hosting and routing.

## Structure

| Component           | Source                        | Role                                                      |
|---------------------|-------------------------------|-----------------------------------------------------------|
| Application builder | `Application.cs`              | Configures and wraps the native host and registers routes |
| Route definitions   | `Routing/RouteDefinitions.cs` | Defines and registers route classes                       |
| Router              | `Routing/Router.cs`           | Forwards route mapping to the native endpoint builder     |
| Project             | `Laravel.csproj`              | Declares the target framework and ASP.NET Core reference  |

## Running and testing

Register one native EF Core context with `builder.WithDatabase<AppDbContext>()`. The default provider is SQLite and requires a nonempty
`ConnectionStrings:DefaultConnection` value at registration time. The value is not hot-reloaded. Pass an `Action<DbContextOptionsBuilder>` to configure a provider
instead; the callback owns provider selection and does not require the default connection string. Nonrelational providers can be registered for native EF Core use,
and migrations require a separately configured relational FluentMigrator runner. SQLite is tested; other providers are not certified.
The context is scoped through native DI and remains available for `DbSet` and LINQ queries.

## Database migrations

Use `Application.ConfigureCommands(args, builder => { /* register services and routes */ }).RunAsync()` for a command-aware application. The callback configures
the same native host in web and command modes. `migrate` applies pending migrations, and `migrate:rollback` rolls back one numeric migration version.
Commands don't start the server and return a nonzero exit code on failure. Unknown commands and options fail before host configuration. Use an application-level
`--` after the command to pass native host options, for example `migrate -- --environment Development`. Without a command, native arguments such as
`--urls http://localhost:5000` or `Key=value` pass through unchanged. Existing `Application.Configure(args)` and `app.RunAsync()` remain available.
Each command application runs once. After execution, its `Error` property retains an operation or cleanup exception, including both when they occur together.
The command boundary logs safe error types, not SQL or connection strings; command mode filters FluentMigrator's SQL logs.

Set `migrateOnStartup: true` in `WithDatabase` to run the configured native runner in a fresh scope before the command-aware web host starts.
The default is false; service registration and the existing `Application.Configure(...).Build().RunAsync()` path do not migrate.
Startup and commands use the same configured runner and native version history. A migration or cleanup failure prevents startup.
Startup filters FluentMigrator logs to avoid exposing SQL; its failure log contains only the operation and error type.
The native runner is synchronous: cancellation and lease loss are checked before and after migration, but cannot interrupt or roll back a run in progress.
Without a lock provider, run only one migration runner per database and coordinate deployments externally.

For opt-in coordination, register an application-supplied `Laravel.Database.IMigrationLockProvider` and a `MigrationLockOptions` instance in native DI.
Use the same stable, nonsecret resource key for every process targeting the database, and provide positive, bounded acquisition and lease durations.
Keys may contain only ASCII letters, digits, hyphens, underscores, colons, and periods; never put connection strings or credentials in keys.
The provider must honor acquisition cancellation and maintain cross-process exclusive ownership, renewing as needed, until the lease is disposed even if it reports
loss through its `Lost` cancellation token. A provider unable to guarantee ownership through disposal must not be used.
The coordinator acquires before resolving the native runner, holds the lease through runner and scope cleanup, and disposes it on success or failure.
The lock coordinates active runners; it is not a durable recovery marker.

Configure FluentMigrator to scan the application's migration assembly, then use the coordinator for explicit migration operations:

```csharp
using FluentMigrator;
using FluentMigrator.Runner;
using Laravel.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

var connectionString = "Data Source=widgets.db";
builder.WithDatabase<AppDbContext>(
    options => options.UseSqlite(connectionString),
    runner => runner.AddSQLite().WithGlobalConnectionString(connectionString)
        .ScanIn(typeof(CreateWidgets).Assembly).For.Migrations());
await using var app = builder.Build();
var runner = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();
await runner.MigrateUpAsync();
await runner.RollbackAsync(1);

[Migration(20260101001)]
public sealed class CreateWidgets : Migration
{
    public override void Up() => Create.Table("widgets")
        .WithColumn("id").AsInt64().PrimaryKey().Identity()
        .WithColumn("name").AsString(255).NotNullable();
    public override void Down() => Delete.Table("widgets");
}
```

FluentMigrator orders migrations by unique numeric version and stores history in its `VersionInfo` table, not Laravel PHP's migration history. Append new versions
instead of changing shipped migrations. `RollbackAsync(1)` rolls back one migration, not a Laravel-style batch. Direct use of FluentMigrator's native runner bypasses
the coordinator and its lock; all processes must use the coordinator, commands, or startup for coordination to apply.

When no EF provider callback is supplied, the default runner uses SQLite and the default connection string. It does not scan migration assemblies automatically.
When an EF provider callback is supplied, configure the runner explicitly with `configureMigrations`; its connection is independent of the EF context connection.
Use a shared database connection string when both must reach the same database. A private SQLite in-memory connection is not shared between them.

FluentMigrator and the database provider determine supported schema operations and transaction behavior. Dropping a column destroys its data; recreating it cannot
restore the values. Custom generators are trusted to generate appropriate SQL. For nontransactional operations or engines that commit DDL implicitly, a failure can
leave schema and history inconsistent. There is no durable failure marker or automatic retry guard. Stop all runners and inspect the schema, history, and migration.
Restore schema and history to the pre-migration state from backup or reviewed administrative SQL, without undoing earlier successful migrations unless intended.
Disable automatic process restarts or startup migration until reconciliation is complete.

## Routes

Route definitions receive a `Router` and map handlers with `Get`, `Post`, `Put`, `Patch`, `Delete`, `Options`, `Query`, `Match`, or `Any`. These methods
return `RouteHandlerBuilder`; `Group("/api")` returns `RouteGroupBuilder`. Use native `MapGroup`, `MapGet`, `WithName`, authorization conventions, and endpoint
filters on those builders. `Match` forwards its method list to `MapMethods`, and `Any` forwards to `Map`.

ASP.NET Core owns matching, method semantics, binding, service resolution, middleware, and request error reporting. `app.Routes` and unprefixed route definitions
share one root router. Use `routes.Prefix("/api").WithMiddleware<T>().Group(api => { ... })` to map member endpoints and nested groups with an inherited stack.
Use `WithRoutes<ApiRoutes>(prefix: "/api")` to mount one definition under a native group. The prefix defaults to `""`; direct DI registrations remain unprefixed.
It is explicit startup configuration, not hot-reloaded, and does not imply API middleware, statelessness, or authentication.
The callback executes synchronously. Group middleware runs only on selected member endpoints, not same-prefix nonmembers, 404s, or 405s. Migrate prefix-wide groups by
moving their endpoints inside the callback; configure native host middleware on `app.NativeApp` when it must run for other requests.

Endpoint middleware wraps the native request delegate and result execution. Declarations run outer group, inner group, then route, in registration order.
Group and route replacements run in that order and replace each matching type in place; a missing type adds nothing. Exclusions then remove every matching resulting
type, including route-local entries. Neither operation changes native host middleware. Native authorization can run before endpoint middleware; don't rely on endpoint
middleware to establish identity for native authorization. The `LARAVEL002` analyzer warns about repeated types within a fluent chain or consecutive calls on the
same local group or route variable. It cannot determine duplicates across arbitrary control flow or method calls.
Configure and map MVC independently;
the library does not alter its application model. Native endpoints, host constraints,
fallbacks, and `LinkGenerator` remain available without a Laravel-specific layer.

The framework package delivers a C# source generator as an analyzer. It emits an assembly registry for accessible concrete `IMiddleware` implementations and
classes marked `[Laravel.Controller]`; both receive scoped concrete registrations. `Build()` invokes the registry once for each distinct assembly containing a
`WithRoutes<T>()` definition, before building the native host. This explicit assembly boundary avoids assembly graph scanning and process-wide state. An assembly
without a registry contributes nothing. An assembly without a selected route definition needs explicit registrations, as do conventional middleware and arbitrary
services. The marker supports minimal-API service binding; it does not configure MVC or prevent native MVC controller discovery.

Existing unkeyed concrete DI registrations win, including factories, instances, and other lifetimes. An interface-only or keyed registration does not replace
the unkeyed concrete default. Register constructor dependencies normally. Registry failures propagate before host creation; discard the builder after a failure,
because earlier registries may have changed its service collection. Native DI owns activation and reports missing dependencies.

This does not provide typed controller-expression routes, domain-label capture, or name prefixes. Use native handlers with request-scoped controller injection,
explicitly registered services, host constraints, endpoint filters, and host middleware. Host constraints do not authorize
tenants. Mapping failures dispose the host; if disposal also fails, both errors remain visible.

Use the build and test commands in the [root README](../README.md). The library is not a standalone application.

See [agent guidance](AGENTS.md) for the host boundary and implementation invariants.

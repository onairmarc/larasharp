# Laravel library agent guidance

Read the [root agent guidance](../AGENTS.md) first.

## Role

This project provides Laravel-inspired application setup and route definitions on native ASP.NET Core.

## Key files

- `Laravel.csproj` — framework target and ASP.NET Core framework reference.
- `Application.cs` and `Foundation/ApplicationBuilder.cs` — native host wrapper, route registration, and host construction.
- `Foundation/ServiceProvider.cs` — explicit provider registration and boot contract.
- `Foundation/GeneratedServiceRegistryAttribute.cs` — generated service registry contract.
- `Routing/RouteDefinitions.cs` — route-definition contract and registration and mapping helpers.
- `Routing/PendingRouteGroup.cs` — prefix and middleware configuration for route groups.

## Invariants

- Typed host settings live in `ApplicationOptions` and map once to `WebApplicationOptions`; `ApplicationName` governs native MVC discovery when the host entry
  assembly differs from the application assembly.
- Route definitions are registered as singletons and mapped in registration order during `BuildAsync()`.
- Explicit providers register immediately and boot in selection order before route mapping; automatic discovery is not implemented.
- Registering the same route-definition type twice fails.
- `BuildAsync()` returns a `Laravel.Application` wrapper exposing the native `WebApplication` through `NativeApp`; ASP.NET Core owns routing and host behavior.
- A boot or mapping failure awaits host disposal; disposal failure is preserved with the operation failure.
- The wrapper supports asynchronous disposal only. The native run loop owns disposal once entered; synchronous URL setup failure leaves it to the caller.
- Definitions receive a per-host `Router` that forwards directly to native endpoint builders.
- `WithRoutes<T>(prefix: "/api")` mounts only that registration under a native group; the default and direct DI registrations use the root router.
  The prefix is startup-only and does not imply API middleware, statelessness, or authentication.
- ASP.NET Core owns method matching, binding, groups, endpoint conventions, middleware, MVC, and request error reporting. Callback-group middleware applies only to
  selected member endpoints. Route middleware wraps the native endpoint delegate; exclusions apply to inherited and route-local middleware after replacements.
- Generated scoped defaults apply only to assemblies selected through `WithRoutes<T>()`, before native host build; explicit concrete registrations win.
- Applications register other services and configure MVC independently. Host constraints do not capture domain labels or authorize tenants.
- The framework package carries the generator analyzer; build the generator before packing without adding a runtime dependency.
- The library build generates insert, update, delete, create, alter, rename, inspection, execution, and conditional migration stages.
  Consumer builds use the library's compiled stages. See the [generator guide](../Laravel.Generators/README.md) for the baseline, diagnostics, and upgrade checks.
- Shared generic column type and option contracts and forwarding adapters are generated; column data types and system methods retain their conversion seams.
- Embedded-script execution retains its handwritten assembly-selection seam and shared expression collection. Schema `Exists` queries remain deferred.
- Preserve migration convenience expressions, adapter-owned roots and reversal, mutable index conversions, and native connection callbacks.
- `WithDatabase<TContext>()` registers one scoped native EF Core context. SQLite requires `ConnectionStrings:DefaultConnection` unless a provider callback is supplied.
- Configure migrations with Laravel-owned options in a selected provider's `Register`; provider `Boot` precedes command and startup execution.
- FluentMigrator's native scoped runner orders migrations by numeric version and manages `migrations` history, not Laravel PHP history or old `VersionInfo` data.
- External migration adapters own provider registration, parameter syntax, database integration, and transaction guarantees. Only SQLite is live-tested here.
- Retained `migration_identities` reservations protect stable origins and IDs. See the library README for conversion and recovery.
- `MigrationCoordinator` holds an optional application-provided lease through native runner and scope cleanup. Direct native runner calls bypass coordination.
- `Application.RunAsync(args, configure)` selects command or web mode before creating the native host; command-mode native arguments follow the first application-level
  `--`. Typed `ApplicationOptions` settings reach every mode; explicit settings control the native host environment while native configuration may retain argument values.
- Static startup replaces command-aware `Configure` and `ConfigureCommands`; public `CommandApplication.Error` is removed. Failures use exit codes and existing output.
- `WithDatabase(..., migrateOnStartup: true)` opts the command-aware web host into migrations before startup; direct `RunAsync()` remains unchanged.

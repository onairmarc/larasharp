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
- `Database/Migrations/Migration.cs` and `Database/Schemas/` — EF migration adapter and schema operations.

## Invariants

- Route definitions are registered as singletons and mapped in registration order during `BuildAsync()`.
- Explicit providers register immediately and boot in selection order before route mapping; automatic discovery is not implemented.
- Registering the same route-definition type twice fails.
- `BuildAsync()` returns a `Laravel.Application` wrapper exposing the native `WebApplication` through `NativeApp`; ASP.NET Core owns routing and host behavior.
- A boot or mapping failure awaits host disposal; disposal failure is preserved with the operation failure.
- The wrapper supports asynchronous disposal only. The native run loop owns disposal once entered; synchronous URL setup failure leaves it to the caller.
- Definitions receive a per-host `Router` that forwards directly to native endpoint builders.
- `WithRoutes<T>(prefix: "/api")` mounts only that registration under a native group; the default and direct DI registrations use the root router. The prefix is
  startup-only and does not imply API middleware, statelessness, or authentication.
- ASP.NET Core owns method matching, binding, groups, endpoint conventions, middleware, MVC, and request error reporting. Callback-group middleware applies only
  to selected member endpoints. Route middleware wraps the native endpoint delegate; exclusions apply to inherited and route-local middleware after replacements.
- Generated scoped defaults apply only to assemblies selected through `WithRoutes<T>()`, before native host build; explicit concrete registrations win.
- Applications register other services and configure MVC independently. Host constraints do not capture domain labels or authorize tenants.
- The framework package carries the generator analyzer; build the generator before packing without adding a runtime dependency.
- EF owns migration discovery, metadata, history, and execution; applications own their migrations and snapshots. Keep native operations available through
  `Schema.NativeBuilder`, and select the same model registries at design time and runtime. See the [library guide](README.md) for schema and provider limits.
- Preserve generated target models for SQLite table rebuilds in both directions. After failed provider DDL, inspect schema and EF history before recovery.
- Keep separate application-owned migration sets and snapshots when provider models differ. EF's native tooling and bundles own deployment; never promise
  universal transactional DDL rollback. MySQL timestamps require a consistent UTC convention and lose precision beyond the configured column precision.

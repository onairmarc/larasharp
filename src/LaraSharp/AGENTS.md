# LaraSharp library agent guidance

Read the [root agent guidance](../../AGENTS.md) first.

## Role

Define framework types and implement runtime behavior here, including the public APIs that applications and packages use. Group types by LaraSharp component,
such as `Auth/` (`LaraSharp.Auth`), `Routing/` (`LaraSharp.Routing`), and `Database/Migrations/` (`LaraSharp.Database.Migrations`).

Use `With*` for builder capabilities (`WithDatabase`, `WithAuthentication`), `Add*` for individual registrations (`AddScoped`, `AddRegistry`), and `Use*` for pipeline
behavior (`UseAuthentication`). When a capability has a default type, let the non-generic overload call the generic implementation.

## Key files

- `LaraSharp.csproj` — framework target and ASP.NET Core framework reference.
- `Application.cs` and `Foundation/ApplicationBuilder.cs` — native host wrapper, route registration, and host construction.
- `Foundation/ServiceProvider.cs` — explicit provider registration and boot contract.
- `Auth/Providers/AuthServiceProvider.cs` — browser authentication services, migration registration, and middleware.
- `Auth/Access/` and `Auth/RBAC/` — [gates, policies, roles, and permissions](README.md#authorization). Keep `RBAC` uppercase in identifiers.
- `Foundation/GeneratedServiceRegistryAttribute.cs` — generated service registry contract.
- `Routing/RouteDefinitions.cs` — route-definition contract and registration and mapping helpers.
- `Routing/Router.cs` — native endpoint mapping and group creation.
- `Routing/PendingRouteGroup.cs` — prefix and middleware configuration for route groups.
- `Database/Migrations/Migration.cs` and `Database/Schemas/` — EF migration adapter and schema operations.

For [provider ordering](README.md#service-providers), [host disposal](README.md#application-lifecycle), and [migration recovery](README.md#migrations), review
the corresponding library contract. Run the [root checks](../../README.md#contributing) with a disposable MySQL server.

## Invariants

- Route definitions are registered as singletons and mapped in registration order during `BuildAsync()`.
- Explicit providers register immediately and boot in selection order before route mapping; automatic discovery is not implemented.
- `WithAuthentication()` and `WithAuthentication<TUser>()` select the EF user model and boot authentication before application providers. Keep shipped migrations in
  `Auth/Database/Migrations/` immutable. Add a new migration for each schema change and register it in the auth provider.
- Registering the same route-definition type twice fails.
- `BuildAsync()` returns a `LaraSharp.Application` wrapper exposing the native `WebApplication` through `NativeApp`; ASP.NET Core owns routing and host behavior.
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
- LaraSharp owns explicit migration registration, ordering, execution, and history; EF provider services generate SQL. Native EF migrations are separate. Keep
  `Schema.NativeBuilder` available and select the same model registries at design time and runtime.
- The scoped framework database provider owns provider-specific migration SQL; Pomelo MySQL is the only built-in implementation and consumers may replace it. The
  runner owns migration ordering and history. Startup migration is opt-in; after failed MySQL DDL, inspect the schema and history before recovery.
- Preserve existing SQLite behavior outside the runner, including native EF target models for table rebuilds. Never promise universal transactional DDL rollback.
  MySQL timestamps require a consistent UTC convention and lose precision beyond the configured column precision.

# Laravel library agent guidance

Read the [root agent guidance](../AGENTS.md) first.

## Role

This project provides Laravel-inspired application setup and route definitions on native ASP.NET Core.

## Key files

- `Laravel.csproj` — framework target and ASP.NET Core framework reference.
- `Application.cs` — application builder, route registration, and native host construction.
- `Routing/RouteDefinitions.cs` — route-definition contract and registration and mapping helpers.

## Invariants

- Route definitions are registered as singletons and mapped in registration order during `Build()`.
- Registering the same route-definition type twice fails.
- `Build()` returns a `Laravel.Application` wrapper exposing the native `WebApplication` through `NativeApp`; ASP.NET Core owns routing and host behavior.
- A mapping failure disposes the application; disposal failure is preserved with the mapping failure.
- Definitions receive a per-host `Router` that forwards directly to native endpoint builders.
- ASP.NET Core owns method matching, binding, groups, endpoint conventions, middleware, MVC, and request error reporting. Application route middleware uses
  path-prefix matching, not native endpoint-group membership. Route middleware wraps the native endpoint delegate; route exclusions bypass matching Laravel
  path-group middleware when an endpoint has been selected.
- Generated scoped defaults apply only to assemblies selected through `WithRoutes<T>()`, before native host build; explicit concrete registrations win.
- Applications register other services and configure MVC independently. Host constraints do not capture domain labels or authorize tenants.
- The framework package carries the generator analyzer; build the generator before packing without adding a runtime dependency.

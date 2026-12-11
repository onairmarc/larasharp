# Glossary

## Product and components

- **Laravel for C#** — a C# framework that brings familiar Laravel concepts to idiomatic .NET and ASP.NET Core.
- **Application builder** — the wrapper that configures a native ASP.NET Core application and registers route definitions.
- **Application options** — typed native host startup settings passed to `Application.Configure`.
- **Application** — the asynchronously disposable wrapper returned by `BuildAsync()`, exposing its root router and the native host.
- **Service provider** — an explicitly selected application or package class that registers services and boots before route mapping.
- **Migration provider adapter** — an `IMigrationProvider` implementation that registers a matching native database processor and generator and parameter syntax.
- **Migration identity** — the stable origin and class name reserved for a numeric migration version, retained even after rollback.
- **Published migration** — a public application class marked `[PublishedMigration<T>]` that replaces package migration `T`. Publication writes it to
  `Database/Migrations/{timestamp}_{ClassName}.cs` in the application's `Database.Migrations` namespace. Unreplaced package migrations run directly.
- **Migration history** — FluentMigrator's numeric version record in `migrations`, separate from Laravel PHP history and old `VersionInfo` tables.
- **Route definition** — an application-owned implementation of `IRouteDefinition` that registers routes with a Laravel router during host build.
- **Definition prefix** — the explicit startup-only native route pattern passed to `WithRoutes<T>(prefix: "/api")`; it defaults to `""`, is not hot-reloaded,
  and implies no API middleware, statelessness, or authentication.
- **Controller marker** — `Laravel.Http.ControllerAttribute`, which opts a class into scoped concrete registration for minimal-API service injection, not MVC mapping.
- **Generated assembly registry** — an assembly attribute emitted by the generator that adds scoped service defaults when a route definition selects that assembly.
- **Router** — a per-host wrapper that forwards route mapping to an ASP.NET Core endpoint builder.
- **Route group** — a native ASP.NET Core group sharing a path prefix and endpoint conventions with its member endpoints and nested groups. Laravel callback
  groups use that membership for inherited endpoint middleware.
- **Host constraint** — native endpoint metadata that restricts matching by host; it does not capture host labels or authorize tenants.
- **Endpoint filter** — a native ASP.NET Core handler filter that can inspect, wrap, or short-circuit endpoint execution.
- **Native builder** — the underlying `WebApplicationBuilder` exposed for host and service configuration.
- **Native host** — the `WebApplication` exposed by `Application.NativeApp`, where consumers can map native minimal endpoints outside Laravel route definitions.

## Process and tooling

- **ADR** — architecture decision record, a durable record of a significant decision and its tradeoffs. See the
  [decision guide](./decisions/README.md).
- **xUnit** — the test framework used by `Laravel.Tests`.
- **ASP.NET Core** — the .NET framework that owns hosting, routing, and request processing for the library's native application.

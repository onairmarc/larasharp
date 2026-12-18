# Glossary

## Product and components

- **Laravel for C#** — a C# framework that brings familiar Laravel concepts to idiomatic .NET and ASP.NET Core.
- **Application builder** — the wrapper that configures a native ASP.NET Core application and registers route definitions.
- **Application** — the asynchronously disposable wrapper returned by `BuildAsync()`, exposing its root router and the native host.
- **Service provider** — an explicitly selected application or package class that registers services and boots before route mapping.
- **Route definition** — an application-owned implementation of `IRouteDefinition` that registers routes with a Laravel router during host build.
- **Definition prefix** — the explicit startup-only native route pattern passed to `WithRoutes<T>(prefix: "/api")`; it defaults to `""`, is not hot-reloaded, and
  implies no API middleware, statelessness, or authentication.
- **Controller marker** — `Laravel.Http.ControllerAttribute`, which opts a class into scoped concrete registration for minimal-API service injection, not MVC
  mapping.
- **Generated assembly registry** — an assembly attribute emitted by the generator that adds scoped service defaults when a route definition selects that
  assembly.
- **Model registry** — a generated collection of an assembly's model types, explicitly selected through `WithDatabase` for an EF context.
- **Migration** — an application-owned EF Core migration; the Laravel migration base adapts schema operations to native EF migration operations.
- **Migration set** — an application-owned group of EF migrations and its snapshot; providers with different models need separate sets.
- **Migration bundle** — an EF-generated executable that applies migrations using native EF tooling and provider behavior.
- **Schema blueprint** — the table definition used by `Schema.Create` to collect columns and indexes as native EF operations.
- **Router** — a per-host wrapper that forwards route mapping to an ASP.NET Core endpoint builder.
- **Route group** — a native ASP.NET Core group sharing a path prefix and endpoint conventions with its member endpoints and nested groups. Laravel callback
  groups use that membership for inherited endpoint middleware.
- **Host constraint** — native endpoint metadata that restricts matching by host; it does not capture host labels or authorize tenants.
- **Endpoint filter** — a native ASP.NET Core handler filter that can inspect, wrap, or short-circuit endpoint execution.
- **Native builder** — the underlying `WebApplicationBuilder` exposed for host and service configuration.
- **Native host** — the `WebApplication` exposed by `Application.NativeApp`, where consumers can map native minimal endpoints outside Laravel route definitions.

## Process and tooling

- **Contribution gate** — the GitHub PR policy that checks the target branch and, except for exempt changes and trusted authors, an approved linked issue.
- **Claim marker** — a bot-authored comment prefix that records a PR's issue claim on the PR or issue so GitHub tooling can track and release it.
- **ADR** — architecture decision record, a durable record of a significant decision and its tradeoffs. See the [decision guide](./decisions/README.md).
- **xUnit** — the test framework used by `Laravel.Tests`.
- **ASP.NET Core** — the .NET framework that owns hosting, routing, and request processing for the library's native application.

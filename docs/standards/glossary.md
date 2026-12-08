# Glossary

## Product and components

- **Laravel for C#** — a C# framework that brings familiar Laravel concepts to idiomatic .NET and ASP.NET Core.
- **Application builder** — the wrapper that configures a native ASP.NET Core application and registers route definitions.
- **Route definition** — an application-owned implementation of `IRouteDefinition` that registers routes with a Laravel router during host build.
- **Router** — a per-host collection of Laravel delegate and typed MVC action routes and their group configuration, frozen during host build.
- **Route group** — a child router that shares a path prefix, optional name prefix, and middleware with its registrations and nested groups.
- **Route middleware** — DI-registered `IMiddleware` wrapping a selected Laravel endpoint after routing and host middleware that precedes endpoint execution.
  Group middleware runs outer to inner before route-local middleware; native endpoints mapped on the host remain separate.
- **Native builder** — the underlying `WebApplicationBuilder` exposed for host and service configuration.
- **Native host** — the returned `WebApplication`, where consumers can map native minimal endpoints outside Laravel route definitions.

## Process and tooling

- **ADR** — architecture decision record, a durable record of a significant decision and its tradeoffs. See the
  [decision guide](./decisions/README.md).
- **xUnit** — the test framework used by `Laravel.Tests`.
- **ASP.NET Core** — the .NET framework that owns hosting, routing, and request processing for the library's native application.

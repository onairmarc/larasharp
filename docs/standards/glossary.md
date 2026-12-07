# Glossary

## Product and components

- **Laravel for C#** — a C# framework that brings familiar Laravel concepts to idiomatic .NET and ASP.NET Core.
- **Application builder** — the wrapper that configures a native ASP.NET Core application and registers route definitions.
- **Route definition** — an implementation of `IRouteDefinition` that maps endpoints to an ASP.NET Core endpoint route builder.
- **Native builder** — the underlying `WebApplicationBuilder` exposed for host and service configuration.

## Process and tooling

- **ADR** — architecture decision record, a durable record of a significant decision and its tradeoffs. See the
  [decision guide](./decisions/README.md).
- **xUnit** — the test framework used by `Laravel.Tests`.
- **ASP.NET Core** — the .NET framework that owns hosting, routing, and request processing for the library's native application.

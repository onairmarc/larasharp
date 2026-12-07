# 1. Use native endpoint mapping

## Status

Accepted.

## Context

The framework needs explicit route definitions without replacing ASP.NET Core routing or shipping a runnable host.

## Decision

Wrap the native `WebApplicationBuilder` with a small Laravel-style application builder. Register route definitions in
dependency injection through `WithRoutes<T>()`, then build the native `WebApplication` and map the definitions onto it.
The application runs through its native `RunAsync()` method. Expose the native builder for host and service configuration.
ASP.NET Core owns the host lifecycle, endpoint matching, middleware, metadata, binding, and authorization.

## Alternatives and tradeoffs

A custom host and router could provide a framework-specific lifecycle and syntax, but would duplicate native behavior and
increase maintenance and interoperability costs. Native mapping keeps existing ASP.NET Core features and tools available,
at the cost of depending on its hosting and routing APIs. Duplicate definition types are rejected, but arbitrary duplicate
HTTP routes are not detected by this library.

Command-host integration remains unproven and is not part of this decision.

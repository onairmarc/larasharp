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
- `Build()` returns the native `WebApplication`; ASP.NET Core owns routing and host behavior.
- A mapping failure disposes the application; disposal failure is preserved with the mapping failure.

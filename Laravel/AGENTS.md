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
- Definitions receive a per-host `Router`; Laravel owns the MVC action model, while native minimal endpoints mapped on the returned host remain native.
- Verb and group registrations are collected before mapping; nested path and name prefixes compose, and GET also registers HEAD.
- Route and group `IMiddleware` is registered in DI and wraps only its selected endpoint after routing, outer group first and route last.
- Group middleware applies to earlier and later route declarations. Registrations freeze at build; middleware and action failures reach the native host.
- Native minimal endpoints mapped on the returned host do not inherit Laravel middleware. Host middleware remains responsible for pre-routing and authorization needs.

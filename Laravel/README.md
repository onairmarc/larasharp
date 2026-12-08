# Laravel library

The library provides Laravel-inspired application setup while retaining native ASP.NET Core hosting and routing.

## Structure

| Component           | Source                        | Role                                                                     |
|---------------------|-------------------------------|--------------------------------------------------------------------------|
| Application builder | `Application.cs`              | Configures and wraps the native host and registers routes                |
| Route definitions   | `Routing/RouteDefinitions.cs` | Defines and registers route classes                                      |
| Router              | `Routing/Router.cs`           | Forwards route mapping to the native endpoint builder                    |
| Project             | `Laravel.csproj`              | Declares the target framework and ASP.NET Core reference                 |

## Running and testing

Route definitions receive a `Router` and map handlers with `Get`, `Post`, `Put`, `Patch`, `Delete`, `Options`, `Query`, `Match`, or `Any`. These methods
return `RouteHandlerBuilder`; `Group("/api")` returns `RouteGroupBuilder`. Use native `MapGroup`, `MapGet`, `WithName`, authorization conventions, and endpoint
filters on those builders. `Match` forwards its method list to `MapMethods`, and `Any` forwards to `Map`.

ASP.NET Core owns matching, method semantics, binding, service resolution, middleware, and request error reporting. Register services with native DI and configure
middleware on `app.NativeApp` or use `app.Routes.Group("/api").Middleware<T>()` for path-prefix middleware. The latter uses native `UseWhen` and
`StartsWithSegments`: it also applies to unmatched paths under the prefix, not just endpoints in a native route group. Register `IMiddleware` types with native
dependency injection before building the app; middleware runs in registration order at its position in the host pipeline. Configure and map MVC independently;
the library does not alter its application model. Native endpoints, host constraints,
fallbacks, and `LinkGenerator` remain available without a Laravel-specific layer.

This replaces typed controller-expression routes, generated controller registration, domain-label capture, callback groups, name prefixes, and custom route
middleware tied to endpoint groups. Use native handlers, explicitly registered services, host constraints, endpoint filters, and host middleware instead. Host constraints do not authorize
tenants. Mapping failures dispose the host; if disposal also fails, both errors remain visible.

Use the build and test commands in the [root README](../README.md). The library is not a standalone application.

See [agent guidance](AGENTS.md) for the host boundary and implementation invariants.

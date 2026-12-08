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
middleware on `app.NativeApp` or use `app.Routes.Group("/api").WithMiddleware<T>()` for path-prefix middleware. The latter uses native `UseWhen` and
`StartsWithSegments`: it also applies to unmatched paths under the prefix, not just endpoints in a native route group. Middleware runs in registration order at
its position in the host pipeline. Chained calls add middleware in order; each middleware wraps the next. The `LARAVEL002` analyzer warns about repeated types
within a fluent chain or consecutive calls on the same local group or route variable. It cannot determine duplicates across arbitrary control flow or method calls.
Use `routes.Get("/api/item", handler).WithMiddleware<T>()` for middleware on one route and `.WithoutMiddleware<T>()` to bypass matching path-group middleware.
Route middleware wraps the endpoint, including its result execution, in registration order. Exclusions apply to Laravel path-group middleware, not native host
middleware or middleware added directly to a route. If configuring routing explicitly, select the endpoint before the path-group middleware runs.
Use `.ReplaceMiddleware<TBefore, TAfter>()` on a route or path group to put `TAfter` in each matching `TBefore` position. If no matching middleware exists,
the replacement adds nothing. Group replacements apply to matching path-group middleware under the prefix, including unmatched paths; route replacements apply
to matching path-group and route-specific middleware. Neither replaces native host middleware. A group exclusion applies to matching path-group middleware
under its prefix, including unmatched paths; it does not remove native host middleware or route-specific middleware. Exclusions apply regardless of
registration order.
Configure and map MVC independently;
the library does not alter its application model. Native endpoints, host constraints,
fallbacks, and `LinkGenerator` remain available without a Laravel-specific layer.

The framework package delivers a C# source generator as an analyzer. It emits an assembly registry for accessible concrete `IMiddleware` implementations and
classes marked `[Laravel.Controller]`; both receive scoped concrete registrations. `Build()` invokes the registry once for each distinct assembly containing a
`WithRoutes<T>()` definition, before building the native host. This explicit assembly boundary avoids assembly graph scanning and process-wide state. An assembly
without a registry contributes nothing. An assembly without a selected route definition needs explicit registrations, as do conventional middleware and arbitrary
services. The marker supports minimal-API service binding; it does not configure MVC or prevent native MVC controller discovery.

Existing unkeyed concrete DI registrations win, including factories, instances, and other lifetimes. An interface-only or keyed registration does not replace
the unkeyed concrete default. Register constructor dependencies normally. Registry failures propagate before host creation; discard the builder after a failure,
because earlier registries may have changed its service collection. Native DI owns activation and reports missing dependencies.

This replaces typed controller-expression routes, domain-label capture, callback groups, name prefixes, and custom route
middleware tied to endpoint groups. Use native handlers, explicitly registered services, host constraints, endpoint filters, and host middleware instead. Host constraints do not authorize
tenants. Mapping failures dispose the host; if disposal also fails, both errors remain visible.

Use the build and test commands in the [root README](../README.md). The library is not a standalone application.

See [agent guidance](AGENTS.md) for the host boundary and implementation invariants.

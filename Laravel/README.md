# Laravel library

The library provides Laravel-inspired application setup while retaining native ASP.NET Core hosting and routing.

## Structure

| Component           | Source                        | Role                                                                     |
|---------------------|-------------------------------|--------------------------------------------------------------------------|
| Application builder | `Application.cs`              | Configures the host, registers routes, and builds the native application |
| Route definitions   | `Routing/RouteDefinitions.cs` | Defines and registers route classes                                      |
| Router              | `Routing/Router.cs`           | Collects typed controller and delegate routes for one host               |
| Project             | `Laravel.csproj`              | Declares the target framework and ASP.NET Core reference                 |

## Running and testing

Route definitions receive a `Router` and register delegate routes with `Get`, `Post`, `Put`, `Patch`, `Delete`, `Options`, `Query`, `Match`, or `Any`,
and optional `Name`. Append `Action` to register a typed controller action, such as
`routes.GetAction<UsersController, IActionResult>("/users/{id}", controller => controller.Show(default))`. MVC binds the arguments; the expression is not executed.
`Get` and `GetAction` also accept HEAD. `Match` and `MatchAction` take a nonempty method collection and match only those methods. `Any` and `AnyAction` have no method
constraint.
Use `Group("/api", api => { ... })` to share a path prefix and `api.NamePrefix("api.")` to share a name prefix. Nested groups compose both prefixes,
and a name prefix applies to routes declared before or after it.

Register `IMiddleware` implementations as scoped or transient services using `NativeBuilder.Services`, then attach them with `route.Middleware<T>()` or
`group.Middleware<T>()`. Group middleware applies to all routes in the group, including earlier declarations. Nested groups run outer to inner, followed by
route middleware; the first middleware entered exits last. Middleware can short-circuit. ASP.NET Core resolves it from request services and owns error reporting.

The middleware branch runs after endpoint selection and after any host middleware that precedes endpoint execution. Configure middleware needed before routing
or authorization on the native host instead. Missing registrations, cancellation, and middleware or action exceptions propagate to the host request boundary.
Registration is frozen during `Build()`. Native minimal endpoints mapped on the returned `WebApplication` do not acquire Laravel route middleware.

The library replaces MVC action selectors with registered routes and removes unregistered actions from the host's MVC model. This preserves MVC filters and
binding while preventing native controller mapping from exposing other actions. Native minimal endpoints mapped directly on the returned host remain native.
Unsupported route attributes and invalid route registrations fail startup. The host is disposed when route mapping fails; disposal errors are retained.
This selector strategy does not depend on Inertia and does not add Inertia support.

Use the build and test commands in the [root README](../README.md). The library is not a standalone application.

See [agent guidance](AGENTS.md) for the host boundary and implementation invariants.

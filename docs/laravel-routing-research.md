# Laravel routing comparison

Research snapshot: December 2026. This compares documented public APIs, not exhaustive feature parity or runtime tests. A feature not mentioned for a framework
is unverified, not necessarily absent.

## Sources and version scope

- **PHP:** Laravel [13.x routing guide][php-routing] and [controller guide][php-controllers]; the framework's [13.x router implementation][php-router]. These are
  branch references, not a claim about a particular patch release.
- **Rust:** The official [0.x routing guide][rust-routing], pinned to commit `e3798fb8649ac3b934aecc65a6edd5057697620b`. Its [workspace manifest][rust-manifest]
  declares version `0.2.0`; that declaration alone does not establish a published release.
- **Go:** The official [0.x routing guide][go-routing], pinned to commit `0749a0d385f947b61a9f181d4fb821adb9109017`. This is a development-branch snapshot, not a
  claim that the documented features are present in a released version.

Both non-PHP repositories identify `0.x` as their default branch in their official [Rust][rust-repo] and [Go][go-repo] GitHub metadata. Their observed commits
are dated December 8 UTC; they may be later than a reader's local December 7. The PHP docs are independently maintained and the `13.x` links may move.

## Assessment for C# and ASP.NET Core

Apply the mandatory [port guidance](standards/policies/port-guidance.md): upstream features are ideas to evaluate, not a parity checklist. The current
`src/LaraSharp/Routing/Router.cs` forwards handler mapping and groups to native endpoint builders. `src/LaraSharp/Routing/RouteDefinitions.cs` maps registered route
definitions during startup. `BuildAsync()` returns a LaraSharp application wrapper with access to the native `WebApplication`.

| Capability                      | Assessment                                                                                                                                                                                                                                                                                                                   |
|---------------------------------|------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Route cache                     | Do not port PHP's cache command for parity. Consider why Laravel PHP caches routes and how its execution model differs from native ASP.NET Core endpoint mapping. Choose an approach for the C# context.                                                                                                                     |
| Parameters and constraints      | Define the desired C# developer API while considering native ASP.NET Core route patterns, including optional parameters, catch-alls, and inline constraints. Their syntax and semantics differ from Laravel; test the intended cases rather than assuming equivalence. [Native routing][aspnet-routing]                      |
| Model binding and entity lookup | MVC already binds and converts request values. It does not automatically provide Laravel's database entity lookup, scoped child resolution, or missing-model behavior. Consider an idiomatic MVC integration only when a concrete use case justifies its data ownership and failure semantics. [MVC binding][aspnet-binding] |
| Named URLs                      | The router attaches names to native endpoints, and ASP.NET Core provides `LinkGenerator`. Define the desired developer experience first; use the native API or a Laravel-inspired wrapper as fits that experience, not as an automatic choice. [Native routing][aspnet-routing]                                              |
| Resource routes                 | A possible convenience for repeated CRUD conventions, not a runtime requirement. Assess value against C# type safety, discoverability, explicit registration, and existing native controller behavior before adding it.                                                                                                      |
| Domain groups                   | A real routing capability for host-based applications, but not a universal requirement. Evaluate a concrete use case and native endpoint support before designing a library API; a native endpoint is an escape hatch, not proof of equivalent behavior within this router.                                                  |
| Fallbacks and shortcuts         | Use native endpoint and result APIs where they fit; route definitions and direct native endpoints share the host pipeline.                                                                                                                                                                                                   |
| Route listing                   | ASP.NET Core exposes endpoint data through `EndpointDataSource`. A library command or formatted view is optional operational tooling, not a matching requirement. [Native routing][aspnet-routing]                                                                                                                           |
| Middleware and request limits   | Preserve ASP.NET Core pipeline ordering and request-scope behavior. A route-local middleware wrapper cannot replace host middleware needed before routing or authorization. Add timeout or limit APIs only for a demonstrated need and compatible native behavior.                                                           |

These are assessments, not an approved implementation backlog. Native capabilities do not imply that the current LaraSharp-owned registration surface exposes
every native option. Conversely, the absence of a Laravel-named method does not by itself establish a missing C# capability.

## Registration and matching

| Feature     | PHP 13.x                                                                                                | Rust 0.x snapshot                                                                               | Go 0.x snapshot                                                                                |
|-------------|---------------------------------------------------------------------------------------------------------|-------------------------------------------------------------------------------------------------|------------------------------------------------------------------------------------------------|
| Basic route | `Route::get('/users', ...)`; closure or controller action.                                              | `route.get("/users", users::index)`; async closure or handler.                                  | `route.Get("/users", users.Index)`; function literal or handler.                               |
| Methods     | `get`, `post`, `put`, `patch`, `delete`, `options`, `query`, `match`, and `any`.                        | `get`, `post`, `put`, `patch`, `delete`, `options`, `on`, and `any`; GET also answers HEAD.     | `Get`, `Post`, `Put`, `Patch`, `Delete`, `Options`, `Match`, and `Any`; GET also answers HEAD. |
| Route files | `withRouting` loads web routes; `install:api` creates stateless API routes, prefixed `/api` by default. | `with_routing` registers `.web`, `.api`, or ungrouped `.routes`; API prefix defaults to `/api`. | `laravel.Routes` accepts `Web`, `API`, and `Bare`; API prefix defaults to `/api`.              |
| Shortcuts   | `Route::redirect`, `permanentRedirect`, and `view`; redirect accepts a custom status.                   | `redirect`, `permanent_redirect`, `view`, and `inertia`; shortcut views receive shared data.    | `Redirect`, `PermanentRedirect`, `View`, and `Inertia`; `View` accepts data.                   |

Sources: [PHP basic routing][php-routing], [Rust basic routing][rust-routing], and [Go basic routing][go-routing]. The Go guide also documents `Handle` for
standard `http.Handler` integration. The listed methods do not imply other methods are unavailable.

## Parameters and model resolution

- **Required and optional parameters:** All three document `/users/{user}` and the `{name?}` syntax. PHP supplies a default argument; Rust uses `Option` inside
  `Params`; Go reads omitted parameters as an empty string with `PathValue`. Rust and Go document optional segments at the end of a path. Sources: [PHP
  parameters][php-routing], [Rust parameters][rust-routing], [Go parameters][go-routing].
- **Catch-all paths:** Rust documents `{*path}`; Go documents terminal `{path...}`. PHP documents `where('search', '.*')` to allow encoded slashes in the last
  segment; this is not evidence that its semantics match the other two wildcard syntaxes. Sources: [PHP constraints][php-routing], [Rust
  parameters][rust-routing], [Go parameters][go-routing].
- **Constraints:** PHP documents regex `where`, convenience methods such as `whereNumber`, and global `Route::pattern`. Go documents route or router `Where`,
  built-in constraints, regex `Matches`, and custom functions. Rust documents typed `Params` and deserialized enums, with a 404 when parsing fails. Sources: [PHP
  constraints][php-routing], [Rust constraints][rust-routing], [Go constraints][go-routing].
- **Model binding:** PHP and Rust document automatic model injection and `{post:slug}` custom keys. Go documents explicit
  `model.FromRoute[models.Post](r, "post")`, including `{post:slug}` and error handling. PHP additionally documents scoped child bindings, explicit `Route::model`
  and `Route::bind`, and a `missing` callback. Go's guide tells callers to find a nested post through its parent; Rust's nested-resource example describes looking
  up each model by its own parameter. Do not assume automatic parent scoping in those examples. Sources: [PHP model binding][php-routing], [Rust model
  parameters][rust-routing], [Go model parameters][go-routing].

## Groups, links, and precedence

- All three document nested groups with path prefixes, middleware, and host/domain parameters. PHP and Go document route-name prefixes; Rust's guide instead
  documents handler-based links. Sources: [PHP groups][php-routing], [Rust groups][rust-routing], [Go groups][go-routing].
- PHP names individual routes with `name` and generates links with `route`; Go uses `Name` and `urls.Route`. Rust uses `route!(handler, ...)` and
  `redirect!(handler, ...)`; its guide says handler references allow the compiler to find links to renamed or removed handlers. Sources: [PHP named
  routes][php-routing], [Rust linking][rust-routing], [Go named routes][go-routing].
- Rust and Go document static path segments as more specific than parameters, which are more specific than wildcards. Go also documents startup failure for
  overlapping patterns where neither is more specific. For domain routes, Rust says the first registered domain route wins among domain routes; Go says fewer
  domain parameters win. PHP's guide warns that resource routes can precede supplemental routes and recommends registering the latter first. Sources: [Rust
  matching and domains][rust-routing], [Go matching and domains][go-routing], [PHP resource controllers][php-controllers].

## Resource routes

All three document the conventional seven CRUD actions, including both PUT and PATCH for update, plus singleton and nested resources:

- **PHP:** `Route::resource('photos', PhotoController::class)`; `only`, `except`, `apiResource`, `shallow`, `singleton`, and per-action `middlewareFor` /
  `withoutMiddlewareFor`. Resource routes have generated names. [Source][php-controllers].
- **Rust:** `resource!(photos)` discovers public functions with action names; select actions with `resource!(invoices::{index, show})` or `except`, use
  `resource!(photos::comments).shallow()`, and mark a singleton with `single`. `middleware_for` and `without_middleware_for` target actions.
  [Source][rust-routing].
- **Go:** `route.Resource("photos", routing.Resource{...})` registers only nonempty handler fields; `Singleton` handles singleton resources. Nest through a prefix
  and name group; the documented shallow equivalent splits actions across nested and top-level registrations. Per-action middleware is achieved by registering
  action subsets on different routers. [Source][go-routing].

## Operations and other documented behavior

- All three document `route:list` and fallback routes. Rust and Go explicitly document fallback handling for GET and HEAD only, prefix-scoped fallbacks, and
  static files before fallback. The PHP guide's fallback description does not establish identical behavior. Sources: [PHP][php-routing], [Rust][rust-routing],
  [Go][go-routing].
- PHP documents `route:cache` and `route:clear`; its guide warns to regenerate the cache after route changes. This comparison makes no claim about equivalent Rust
  or Go commands. [Source][php-routing].
- Rust and Go document route/group head metadata. Go additionally documents per-route or group `Limits` and `Timeout`, including a 30-second default timeout and
  request-context cancellation. These observations do not establish whether the other frameworks have equivalent APIs. Sources: [Rust][rust-routing],
  [Go][go-routing].

[php-routing]: https://github.com/laravel/docs/blob/13.x/routing.md
[php-controllers]: https://github.com/laravel/docs/blob/13.x/controllers.md
[php-router]: https://github.com/laravel/framework/blob/13.x/src/Illuminate/Routing/Router.php
[rust-routing]: https://github.com/laravel/rust-framework/blob/e3798fb8649ac3b934aecc65a6edd5057697620b/docs/routing.md
[rust-manifest]: https://github.com/laravel/rust-framework/blob/e3798fb8649ac3b934aecc65a6edd5057697620b/Cargo.toml
[go-routing]: https://github.com/laravel/go-framework/blob/0749a0d385f947b61a9f181d4fb821adb9109017/docs/routing.md
[rust-repo]: https://api.github.com/repos/laravel/rust-framework
[go-repo]: https://api.github.com/repos/laravel/go-framework
[aspnet-routing]: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/routing?view=aspnetcore-11.0
[aspnet-binding]: https://learn.microsoft.com/en-us/aspnet/core/mvc/models/model-binding?view=aspnetcore-11.0

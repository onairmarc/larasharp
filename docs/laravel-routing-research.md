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
`src/LaraSharp/Routing/Router.cs` forwards handler mapping and groups to native endpoint builders. `src/LaraSharp/Routing/RouteDefinitions.cs` maps registered
route definitions during startup. `BuildAsync()` returns a LaraSharp application wrapper with access to the native `WebApplication`.

- **Route cache.** Compare PHP's reasons for caching routes with how ASP.NET Core maps endpoints. Add caching only if it solves a problem in the C# application.
- **Parameters and constraints.** Design the C# API around [native route patterns][aspnet-routing]. Test optional parameters, catch-alls, and inline constraints
  because their syntax and behavior differ from Laravel's.
- **Model binding and entity lookup.** [MVC model binding][aspnet-binding] converts request values. Laravel also looks up database entities, scopes child lookups,
  and handles missing models. Before adding those behaviors to MVC, identify a use case, decide who owns the data, and define how failures should work.
- **Named URLs.** The router names native endpoints. Start with how developers should generate links, then decide whether to expose ASP.NET Core's
  [`LinkGenerator`][aspnet-routing] directly or through a Laravel-inspired wrapper.
- **Resource routes.** A helper could reduce repetition in CRUD routes. Weigh that benefit against C# type safety, discoverability, explicit registration, and
  existing controller behavior.
- **Domain groups.** For applications that route by host, check native endpoint support against a concrete use case before designing a library API. Applications
  can register native endpoints directly even when the router lacks an equivalent feature.
- **Fallbacks and shortcuts.** Use native endpoint and result APIs where they fit. Route definitions and direct native endpoints share the host pipeline.
- **Route listing.** ASP.NET Core exposes endpoint data through [`EndpointDataSource`][aspnet-routing]. A command or formatted view could help operators inspect
  routes. Route matching works without either.
- **Middleware and request limits.** Preserve ASP.NET Core pipeline ordering and request scope. Route middleware cannot replace host middleware that must run
  before routing or authorization. Add timeout or limit APIs only when a use case calls for them and native behavior supports them.

These are assessments, not an approved implementation backlog. Native capabilities do not imply that the current LaraSharp-owned registration surface exposes
every native option. Conversely, the absence of a Laravel-named method does not by itself establish a missing C# capability.

## Registration and matching

| Feature | PHP 13.x | Rust 0.x snapshot | Go 0.x snapshot |
|---|---|---|---|
| Basic route | `Route::get('/users', ...)` | `route.get("/users", users::index)` | `route.Get("/users", users.Index)` |
| Handler | Closure or controller action | Async closure or handler | Function literal or handler |
| GET, POST, PUT | `get`, `post`, `put` | `get`, `post`, `put` | `Get`, `Post`, `Put` |
| PATCH, DELETE, OPTIONS | `patch`, `delete`, `options` | `patch`, `delete`, `options` | `Patch`, `Delete`, `Options` |
| Other methods | `query`, `match`, `any` | `on`, `any` | `Match`, `Any` |
| Registration | `withRouting` | `with_routing` | `laravel.Routes` |
| Redirects | `Route::redirect`, `permanentRedirect` | `redirect`, `permanent_redirect` | `Redirect`, `PermanentRedirect` |
| Views | `view` | `view`, `inertia` | `View`, `Inertia` |

All three use `/api` as the default API prefix. In the Rust and Go snapshots, GET routes also answer HEAD requests.

- **PHP:** `withRouting` loads web routes. `install:api` creates stateless API routes. Redirects accept a custom status.
- **Rust:** `with_routing` registers `.web`, `.api`, or ungrouped `.routes`. Shortcut views receive shared data.
- **Go:** `laravel.Routes` accepts `Web`, `API`, and `Bare`. `View` accepts data.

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

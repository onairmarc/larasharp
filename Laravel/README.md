# Laravel library

The library provides Laravel-inspired application setup while retaining native ASP.NET Core hosting and routing.

## Structure

| Component           | Source                        | Role                                                      |
|---------------------|-------------------------------|-----------------------------------------------------------|
| Application builder | `Foundation/ApplicationBuilder.cs` | Configures the native host and registers routes       |
| Application         | `Application.cs`              | Wraps the native host                                     |
| Service provider    | `Foundation/ServiceProvider.cs` | Defines the explicit registration and boot contract     |
| Route definitions   | `Routing/RouteDefinitions.cs` | Defines and registers route classes                       |
| Router              | `Routing/Router.cs`           | Forwards route mapping to the native endpoint builder     |
| Project             | `Laravel.csproj`              | Declares the target framework and ASP.NET Core reference  |

## Running and testing

### Schema expressions

`Laravel.Database.Schemas.SchemaExpression` creates immutable numeric and text expression trees. Use `Number(long)` and `Text(string)` for literals,
`NumberColumn(string)` and `TextColumn(string)` for column references, and `Add`, `Subtract`, `Multiply`, `Divide`, or `Concat` to combine expressions.
Arithmetic operators accept numeric operands; `Concat` accepts text operands. Column names must not be null, blank, or contain NUL characters.
Text literals must not be null or contain NUL characters, but may be empty. Binary operands must not be null.

This type only builds and validates expression trees; this version of the library does not provide a schema migration API or execute these expressions.

### Migration metadata

`Laravel.Database.Migrations` exposes version, maintenance stage, profile, tag, trait, and generated-migration metadata attributes.
Their constructors store the supplied values without validating them. Attribute usage limits the permitted targets and whether an attribute can be repeated.
`IGeneratedMigration` declares initialization and schema collection methods using Entity Framework types. `Laravel.Database.Models.ModelKeyType` declares
integer, UUID, and ULID key kinds.

These declarations do not discover, generate, validate, schedule, or execute migrations. No migration runner or generated implementation is included.

### Entity Framework models

Select generated model registries when configuring the context. Each registry contains the concrete `Model` types generated for its assembly.
Installing a package doesn't select its models; add its registry explicitly.

```csharp
using Microsoft.EntityFrameworkCore;
using MyApplication.Generated;

builder.WithDatabase<AppDbContext>(
    options => options.UseSqlite(connectionString),
    models: models => models.AddRegistry<Models>());
```

Call `AddRegistry` for each application or package registry needed by the context. Repeated selection of the same registry has no effect.
Selection freezes when `WithDatabase` returns. Selected models are added before the context's `OnModelCreating` method, so the context can
override their EF configuration. EF model caching distinguishes registry selections and design-time models.
Configure custom `IModelCacheKeyFactory` replacements in the `WithDatabase` options callback; their keys are preserved alongside registry identity.
`WithDatabase` does not support `UseInternalServiceProvider` because its model services must be registered in EF's internal provider.

### Service providers

Explicitly select application and package providers with `builder.WithProvider<TProvider>()`. Installing a package alone does not register it; automatic
discovery is not implemented. A provider derives from `Laravel.Foundation.ServiceProvider` and overrides `Register(ApplicationBuilder builder)` and optionally
`Boot(Application app)`. Registration runs immediately, sees configuration at that point, and may use `NativeBuilder.Services` without building another container.
Register packages first and application overrides afterward. Native DI selects the last single registration and preserves registration order for enumeration.
Package providers can call `builder.WithRoutes<T>()` during `Register` to contribute route definitions and their generated service registry.

Use `builder.AddSingleton<TService, TImplementation>()`, `AddScoped<TService, TImplementation>()`, and `AddTransient<TService, TImplementation>()`
for fluent service bindings. Use the single-type forms, such as `builder.AddSingleton<TService>()`, to register a concrete service as itself with any of the three
lifetimes. These methods retain native DI lifetime, validation, ordering, and disposal behavior. Use `NativeBuilder.Services` for other registrations, including
factories, instances, and keyed services.

After generated registries and native host build succeed, providers boot synchronously in selection order before route mapping. Nested selection retains call-entry
order. Boot may resolve singletons; create and dispose a scope for scoped services. Providers must not start the host during boot and own their external effects.
The builder owns provider instances but rejects disposable providers; native DI owns disposable services. Each builder is independent and must be used sequentially.
Duplicate provider selection and disposable provider types are rejected before construction. A constructor or registration failure poisons the builder; discard it
and retry with a fresh builder. Earlier side effects are not rolled back. Boot or route mapping failure disposes the host, preserving both failures if disposal fails.
Once build starts, the builder cannot build or select another provider.

### Application lifecycle

Await `builder.BuildAsync()` to build the Laravel wrapper. This replaces `Build()` and is a source and binary breaking change. The wrapper
implements only `IAsyncDisposable`: replace `using` and `Dispose()` with `await using` and `DisposeAsync()`. This lets DI asynchronously
dispose services, including when provider boot or route mapping fails.

```csharp
var builder = Application.Configure(args);
await using var app = await builder.BuildAsync();
var nativeApp = app.NativeApp;
```

Pass `ApplicationOptions` to set native host settings before creating the builder:

```csharp
using Laravel.Foundation;

var options = new ApplicationOptions(args)
{
    ApplicationName = "MyApplication",
    EnvironmentName = "Development",
    ContentRootPath = "/path/to/app",
    WebRootPath = "/path/to/app/wwwroot"
};
var builder = Application.Configure(options);
```

Options snapshot their arguments. `Args` contains the raw command line, and unset host settings use native defaults. `ApplicationName` controls native MVC
application-part discovery when the entry assembly differs from the application assembly; set it before registering MVC services. Explicit settings determine
the native host environment when they conflict with host arguments. Native application configuration can still contain conflicting command-line values.

Use `app.NativeApp` for native ASP.NET Core APIs. When calling `app.RunAsync()`, the native run loop owns disposal after it starts, including
when startup fails. If synchronous URL setup fails before the run loop starts, the caller owns disposal and must await `app.DisposeAsync()`.
When not running the application, the caller owns the wrapper as shown above. Build failures after host creation await host disposal; if
disposal also fails, an `AggregateException` contains the operation error first and disposal error second.

Route definitions receive a `Router` and map handlers with `Get`, `Post`, `Put`, `Patch`, `Delete`, `Options`, `Query`, `Match`, or `Any`. These methods
return `RouteHandlerBuilder`; `Group("/api")` returns `RouteGroupBuilder`. Use native `MapGroup`, `MapGet`, `WithName`, authorization conventions, and endpoint
filters on those builders. `Match` forwards its method list to `MapMethods`, and `Any` forwards to `Map`.

ASP.NET Core owns matching, method semantics, binding, service resolution, middleware, and request error reporting. `app.Routes` and unprefixed route definitions
share one root router. Use `routes.Prefix("/api").WithMiddleware<T>().Group(api => { ... })` to map member endpoints and nested groups with an inherited stack.
Use `WithRoutes<ApiRoutes>(prefix: "/api")` to mount one definition under a native group. The prefix defaults to `""`; direct DI registrations remain unprefixed.
It is explicit startup configuration, not hot-reloaded, and does not imply API middleware, statelessness, or authentication.
The callback executes synchronously. Group middleware runs only on selected member endpoints, not same-prefix nonmembers, 404s, or 405s. Migrate prefix-wide groups by
moving their endpoints inside the callback; configure native host middleware on `app.NativeApp` when it must run for other requests.

Endpoint middleware wraps the native request delegate and result execution. Declarations run outer group, inner group, then route, in registration order.
Group and route replacements run in that order and replace each matching type in place; a missing type adds nothing. Exclusions then remove every matching resulting
type, including route-local entries. Neither operation changes native host middleware. Native authorization can run before endpoint middleware; don't rely on endpoint
middleware to establish identity for native authorization. The `LARAVEL002` analyzer warns about repeated types within a fluent chain or consecutive calls on the
same local group or route variable. It cannot determine duplicates across arbitrary control flow or method calls.
Configure and map MVC independently;
the library does not alter its application model. Native endpoints, host constraints,
fallbacks, and `LinkGenerator` remain available without a Laravel-specific layer.

The framework package delivers a C# source generator as an analyzer. It emits an assembly registry for accessible concrete `IMiddleware` implementations and
classes marked `[Laravel.Http.Controller]`; both receive scoped concrete registrations. `BuildAsync()` invokes the registry once for each distinct assembly containing a
`WithRoutes<T>()` definition, before building the native host. This explicit assembly boundary avoids assembly graph scanning and process-wide state. An assembly
without a registry contributes nothing. An assembly without a selected route definition needs explicit registrations, as do conventional middleware and arbitrary
services. The marker supports minimal-API service binding; it does not configure MVC or prevent native MVC controller discovery.

Existing unkeyed concrete DI registrations win, including factories, instances, and other lifetimes. An interface-only or keyed registration does not replace
the unkeyed concrete default. Register constructor dependencies normally. Registry failures propagate before host creation; discard the builder after a failure,
because earlier registries may have changed its service collection. Native DI owns activation and reports missing dependencies.

This does not provide typed controller-expression routes, domain-label capture, or name prefixes. Use native handlers with request-scoped controller injection,
explicitly registered services, host constraints, endpoint filters, and host middleware. Host constraints do not authorize
tenants. Mapping failures dispose the host; if disposal also fails, both errors remain visible.

Use the build and test commands in the [root README](../README.md). The library is not a standalone application.

See [agent guidance](AGENTS.md) for the host boundary and implementation invariants.

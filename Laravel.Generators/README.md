# Service registry generator

This incremental generator emits an assembly-level registry for eligible middleware and marked controllers in the consuming compilation. The Laravel package
ships the generator under `analyzers/dotnet/cs`; it is not a runtime dependency. The example project references it as an analyzer during local builds.

The generator uses semantic symbols to find concrete `IMiddleware` implementations and classes marked `[Laravel.Http.Controller]`. It supports accessible internal
and nested types, deduplicates partial declarations, and emits fully qualified names in ordinal order. Abstract and static types are ignored. Concrete open generic
or inaccessible candidates produce `LARAVEL001` errors. It emits an empty registry when no classes qualify.

The registry uses native `TryAddScoped<T>` for each concrete type. `ApplicationBuilder` invokes registries for assemblies selected by route definitions, before
building the native host. It does not inspect routes, discover assemblies, activate services, or configure MVC.
For example, `WithRoutes<ApiRoutes>(prefix: "/api")` selects the assembly regardless of its explicit startup-only prefix. The prefix defaults to `""`,
is not hot-reloaded, and does not imply API middleware, statelessness, or authentication.

The bundled analyzer reports `LARAVEL002` when the same middleware type appears more than once in a fluent middleware chain or in consecutive calls on the same
local pending callback-group builder or route variable. The warning appears in the IDE and build output. It does not infer registrations across arbitrary control
flow or method boundaries.
The analyzer does not infer the middleware stack across `ReplaceMiddleware<TBefore, TAfter>()`.

`LARAVEL003` reports malformed migration IDs on the built-in version attributes and invalid published migration attributes. `LARAVEL004` reports duplicate published
identities using those built-in attributes in the current compilation. Custom version-attribute subclasses are checked at runtime because their constructor arguments
may not reveal the migration ID. Runtime registration and reservation checks remain authoritative across assemblies and packages; the analyzer does not discover packages.

Run the build and tests from the [root README](../README.md). Generator-driver and host-backed tests live in `Laravel.Tests/`.
To check compiler rejection, run `dotnet build Laravel.ExampleApp/Laravel.ExampleApp.csproj -p:GeneratorRejectionFixture=true`.
The build must fail with `LARAVEL001` for the generic and inaccessible fixtures in `Laravel.Tests/TestSupport/UnsupportedServiceBuildFixture.cs`.
Run the build again without the property to verify the normal example application.

See [agent guidance](AGENTS.md) for maintenance constraints.

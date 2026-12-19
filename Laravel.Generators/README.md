# Registry generators

This incremental generator emits an assembly-level registry for eligible middleware and marked controllers in the consuming compilation. The Laravel package
ships the generator under `analyzers/dotnet/cs`; it is not a runtime dependency. The example project references it as an analyzer during local builds.

The generator uses semantic symbols to find concrete `IMiddleware` implementations and classes marked `[Laravel.Http.Controller]`. It supports accessible
internal and nested types, deduplicates partial declarations, and emits fully qualified names in ordinal order. Abstract and static types are ignored. Concrete
open generic or inaccessible candidates produce `LARAVEL001` errors. It emits an empty registry when no classes qualify.

The registry uses native `TryAddScoped<T>` for each concrete type. `ApplicationBuilder` invokes registries for assemblies selected by route definitions, before
building the native host. It does not inspect routes, discover assemblies, activate services, or configure MVC. The generated attribute lives in a namespace
derived from the compilation's assembly name. Non-letter and non-digit characters become underscores. This keeps generated attribute names separate across
assemblies with different derived namespaces. For each selected assembly, the builder invokes every `GeneratedServiceRegistryAttribute` once, even when multiple
route definitions select that assembly. For example, `WithRoutes<ApiRoutes>(prefix: "/api")` selects the assembly regardless of its explicit startup-only
prefix. The prefix defaults to `""`, is not hot-reloaded, and does not imply API middleware, statelessness, or authentication.

The bundled analyzer reports `LARAVEL002` when the same middleware type appears more than once in a fluent middleware chain or in consecutive calls on the same
local pending callback-group builder or route variable. The warning appears in the IDE and build output. It does not infer registrations across arbitrary
control flow or method boundaries. The analyzer does not infer the middleware stack across `ReplaceMiddleware<TBefore, TAfter>()`.

`LARAVEL003` reports C# LINQ query expressions as errors and asks for method syntax. The separate style analyzer assembly lets this repository apply the rule
through `Directory.Build.props` without running registry generators in every project. Generated code is not analyzed. Consumers can opt out by setting
`dotnet_diagnostic.LARAVEL003.severity = none` in their own `.editorconfig`.

## Model registry generator

The model registry generator finds concrete subclasses of `Laravel.Database.Models.Model` declared in the consuming compilation. It emits
`<RootNamespace>.Generated.Models`, or `Generated.Models` when the root namespace is unavailable. The class implements `IGeneratedModelRegistry` and exposes the
discovered types through its static `Models` property. Types are sorted by fully qualified name, partial declarations are deduplicated, and an empty registry is
emitted when no models qualify. Abstract models are ignored.

`LARAVEL020` is an error for a concrete model that is open generic or inaccessible to assembly-level generated code, including models nested in an unsupported
containing type. Make the model and its containing types accessible and non-generic to register it.

`LARAVEL021` is an error when `RootNamespace` contains an invalid C# identifier. Set it to dot-separated C# identifiers; keyword segments are escaped
automatically.

The registry is a standalone compile-time list of model types. It does not configure Entity Framework, discover models from referenced assemblies, or register
models with an application.

Run the build and tests from the [root README](../README.md). Generator-driver and host-backed tests live in `Laravel.Tests/`. To check compiler rejection, run
`dotnet build Laravel.ExampleApp/Laravel.ExampleApp.csproj -p:GeneratorRejectionFixture=true`. The build must fail with `LARAVEL001` for the generic and
inaccessible fixtures in `Laravel.Tests/TestSupport/UnsupportedServiceBuildFixture.cs`. Run the build again without the property to verify the normal example
application.

See [agent guidance](AGENTS.md) for maintenance constraints.

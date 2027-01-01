# LaraSharp.Generators

## Structure

`ServiceRegistryGenerator.cs`, `ModelRegistryGenerator.cs`, and `PolicyRegistryGenerator.cs` use `GeneratedTypeEligibility.cs` to check whether emitted code can
reference a type. `DatabaseTypeNames.cs` names the database contracts. `DuplicateMiddlewareAnalyzer.cs` checks middleware declarations.

## Service registry generator

This incremental generator emits an assembly-level registry for eligible middleware and marked controllers in the consuming compilation. The LaraSharp package
ships the generator under `analyzers/dotnet/cs`; it is not a runtime dependency. The example project references it as an analyzer during local builds.

The generator uses semantic symbols to find concrete `IMiddleware` implementations and classes marked `[LaraSharp.Http.Controller]`. It supports accessible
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

The separate [analyzers project](../LaraSharp.Analyzers/README.md) owns the `LARAVEL003` style rule.

## Model registry generator

The model registry generator finds concrete subclasses of `LaraSharp.Database.Models.Model` declared in the consuming compilation. It emits
`<RootNamespace>.Generated.Models`, or `Generated.Models` when the root namespace is unavailable. The class implements `IGeneratedModelRegistry` and exposes the
discovered types through its static `Models` property. Types are sorted by fully qualified name, partial declarations are deduplicated, and an empty registry is
emitted when no models qualify. Abstract models are ignored.

`LARAVEL020` is an error for a concrete model that is open generic or inaccessible to assembly-level generated code, including models nested in an unsupported
containing type. Make the model and its containing types accessible and non-generic to register it.

`LARAVEL021` is an error when `RootNamespace` contains an invalid C# identifier. Set it to dot-separated C# identifiers; keyword segments are escaped
automatically.

The registry is a standalone compile-time list of model types. It does not configure Entity Framework, discover models from referenced assemblies, or register
models with an application.

## Policy registry generator

`PolicyRegistryGenerator` emits an assembly-level `GeneratedPolicyAttribute` for each concrete subclass of `LaraSharp.Auth.Access.Policy<TPrincipal, TModel>` in
the consuming compilation. Each attribute identifies the model and policy types. The generator follows indirect inheritance and counts partial classes once. Use
the selected user type for human-only policies or `IPrincipalIdentity` for policies that also accept service accounts. Model registrations and action parameters
treat `dynamic` and `object` as the same runtime type, including in arrays and generic arguments. Registering both `List<dynamic>` and `List<object>` triggers
`LARAVEL031`.

- `LARAVEL030`: The policy or a containing type is open generic or inaccessible to assembly-level code.
- `LARAVEL031`: Two policies in the compilation target the same model.
- `LARAVEL032`: A public instance method ending in `Async`, except `BeforeAsync`, has an invalid signature. Use a non-generic method that takes `TPrincipal` and
  optionally `TModel` by value. Return `bool` or `LaraSharp.Auth.Access.AuthorizationResponse` directly or through `Task<T>` or `ValueTask<T>`.

All three diagnostics are errors. The generator omits conflicting or invalid mappings.

## Running and testing

Run the [root build and tests](../../README.md#contributing). In `tests/LaraSharp.Tests/`, `ServiceRegistryGeneratorTests.cs`,
`PolicyRegistryGeneratorTests.cs`, and `ModelRegistryGeneratorTests.cs` exercise generated output. `ModelRegistryIntegrationTests.cs` covers runtime use, and
`DuplicateMiddlewareAnalyzerTests.cs` checks diagnostics.

To check compiler rejection, run `dotnet build src/LaraSharp.ExampleApp/LaraSharp.ExampleApp.csproj -p:GeneratorRejectionFixture=true`. The build must fail with
`LARAVEL001` for the generic and inaccessible fixtures in `tests/LaraSharp.Tests/TestSupport/UnsupportedServiceBuildFixture.cs`. Run the build again without the
property to verify the normal example application.

See [agent guidance](AGENTS.md) for maintenance constraints.

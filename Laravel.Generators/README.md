# Generators

`MigrationAdapterGenerator` reads the pinned FluentMigrator 8.0.1 symbols and generates the mapped insert, update, delete, create, alter, rename, schema inspection,
execution, and conditional stages in the library build. It emits the Laravel-owned interfaces and their fully qualified native adapters together, including shared
generic column types and options. All mapped families are emitted without a configuration switch. The generator runs only when `MigrationOperations` is declared
in the compilation's source. Consumer compilations use the library's compiled types and receive no migration adapter sources or diagnostics.

`MigrationAdapterContract` records the mapped stages and pinned signatures. `LARAVEL100` is an error for a missing stage; `LARAVEL102` is an error for a missing
or incompatible pinned signature. Supported additions on mapped stages are generated; unsupported additional methods and inherited method collisions are omitted
with informational `LARAVEL101` diagnostics. The frozen `Laravel.Tests/TestSupport/MigrationPublicApi.txt` is an independent required subset of the public API.

When upgrading FluentMigrator, inspect the new native signatures and generator diagnostics, review the mappings and conversions, and run the generator and migration
tests. Do not update the baseline automatically: change the pinned signatures and frozen public API fixture deliberately only when the supported baseline changes.
Check inherited members, overloads, defaults, and returned stages as well as the package consumer build.

The handwritten seams preserve behavior that a mechanical forward cannot supply:

- `MigrationOperations`, `MigrationTable`, and `MigrationColumn` provide convenience operations that create and modify expressions directly.
- `LaravelMigrationAdapter` owns expression collection, automatic scripts and reversal, failure context, the migration assembly, and native operation roots.
- `ExecuteOperations.EmbeddedRoot` and `ResourceServices` select the declaring migration's assembly while sharing the original expression collection.
- Schema `Exists` queries execute when called, not when their stages are constructed.
- `IndexColumn` exposes mutable native column properties and converts the direction enum. `ColumnDataTypeAdapter` shares property changes with the owned data type.
- Native connection callbacks keep their native connection and transaction arguments; system method values convert to the native enum.

`MigrationSourceGenerator` runs in any compilation that declares public migrations with a version. It emits an internal source catalog that carries each migration's
version, class name, and C# source text, so publishing reads the source from the compiled assembly. Packages do not list embedded resources or source descriptors by
hand. `ApplicationBuilder.WithPackageMigrations<TProvider>()` finds that catalog in the provider's assembly.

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

`LARAVEL003` reports non-public migration classes and invalid `[PublishedMigration<T>]` attributes. `LARAVEL004` reports two published
classes that replace the same package migration. Runtime registration and reservation checks remain authoritative across assemblies and packages; the analyzer does
not discover packages.

Run the build and tests from the [root README](../README.md). Generator-driver and host-backed tests live in `Laravel.Tests/`.
To check compiler rejection, run `dotnet build Laravel.ExampleApp/Laravel.ExampleApp.csproj -p:GeneratorRejectionFixture=true`.
The build must fail with `LARAVEL001` for the generic and inaccessible fixtures in `Laravel.Tests/TestSupport/UnsupportedServiceBuildFixture.cs`.
Run the build again without the property to verify the normal example application.

See [agent guidance](AGENTS.md) for maintenance constraints.

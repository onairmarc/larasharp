# Generator agent guidance

Read the [root agent guidance](../../AGENTS.md) before changing this module.

## Role and key files

Implement source generators and their compile-time diagnostics here.

- `ServiceRegistryGenerator.cs` emits scoped defaults for middleware and marked controllers.
- `ModelRegistryGenerator.cs` emits model lists. `DatabaseTypeNames.cs` names the model and registry contracts.
- `PolicyRegistryGenerator.cs` emits policy mappings and checks policy types and action signatures.
- `GeneratedTypeEligibility.cs` checks candidates and their containing types for generic parameters and accessibility.
- `DuplicateMiddlewareAnalyzer.cs` reports repeated middleware. Keep style diagnostics in [LaraSharp.Analyzers](../LaraSharp.Analyzers/AGENTS.md).
- `../LaraSharp/LaraSharp.csproj` packages the assembly. `../LaraSharp/Foundation/ApplicationBuilder.cs` selects registries at runtime.

## Invariants

Keep discovery semantic, deterministic, limited to the consuming compilation, and independent of route syntax. Report unsupported concrete candidates as errors.
Keep runtime activation and assembly selection in the LaraSharp library.

The library package delivers this assembly as an analyzer, not a runtime dependency. Use the build and test commands in the [root README](../../README.md) and
maintain generator-driver coverage in `tests/LaraSharp.Tests/`. Document diagnostics in the [module guide](README.md), including the
[rejection build](README.md#running-and-testing), and follow the [static analysis policy](../../docs/standards/policies/static-analysis.md).

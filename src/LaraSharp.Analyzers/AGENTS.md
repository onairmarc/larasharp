# Analyzer guidance

Read the [root agent guidance](../../AGENTS.md) before changing this module.

## Role and key files

Implement Roslyn analyzers for C# style conventions here.

- `LinqQuerySyntaxAnalyzer.cs` reports `LARAVEL003` at the first `from` keyword and excludes generated code.
- `LaraSharp.Analyzers.csproj` declares the Roslyn dependency.
- `../../Directory.Build.props` applies the analyzer to other projects. `../LaraSharp/LaraSharp.csproj` packages it for consumers.
- `../../tests/LaraSharp.Tests/LinqQuerySyntaxAnalyzerTests.cs` covers the diagnostic. Run the [root checks](../../README.md#contributing).

## Invariants

Keep style diagnostics independent of registry generators. The LaraSharp package delivers this assembly as an analyzer, not a runtime dependency. Document
diagnostics in the [analyzer guide](README.md) and maintain analyzer coverage in `tests/LaraSharp.Tests/`.

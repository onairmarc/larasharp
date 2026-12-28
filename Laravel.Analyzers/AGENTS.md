# Analyzer guidance

Read the [root agent guidance](../AGENTS.md) before changing this module.

## Role and key files

`Laravel.Analyzers` enforces C# conventions during compilation.

- `LinqQuerySyntaxAnalyzer.cs` reports `LARAVEL003` at the first `from` keyword and excludes generated code.
- `Laravel.Analyzers.csproj` declares the Roslyn dependency.
- `../Directory.Build.props` applies the analyzer to other projects. `../Laravel/Laravel.csproj` packages it for consumers.
- `../Laravel.Tests/LinqQuerySyntaxAnalyzerTests.cs` covers the diagnostic. Run the [root checks](../README.md#contributing).

## Invariants

Keep style diagnostics independent of registry generators. The Laravel package delivers this assembly as an analyzer, not a runtime dependency. Document
diagnostics in the [analyzer guide](README.md) and maintain analyzer coverage in `Laravel.Tests/`.

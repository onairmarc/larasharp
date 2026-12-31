# LaraSharp.Analyzers

## Structure

The LaraSharp package ships this assembly under `analyzers/dotnet/cs`. The repository applies it through `Directory.Build.props` without running registry
generators in every project.

## LINQ diagnostic

[LinqQuerySyntaxAnalyzer](LinqQuerySyntaxAnalyzer.cs) reports `LARAVEL003` at the first `from` keyword in a LINQ query expression. Use method syntax,
such as `orders.Where(order => order.IsOpen)`. The analyzer skips generated code. Package consumers can opt out by setting
`dotnet_diagnostic.LARAVEL003.severity = none` in their own `.editorconfig`.

## Running and testing

Run the [root build and tests](../../README.md#contributing). See [diagnostic tests](../../tests/LaraSharp.Tests/LinqQuerySyntaxAnalyzerTests.cs) for expected behavior
and [agent guidance](AGENTS.md) for maintenance constraints.

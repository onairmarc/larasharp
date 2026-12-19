# Analyzers

The Laravel package ships this assembly under `analyzers/dotnet/cs`. The repository applies it through `Directory.Build.props` without running registry
generators in every project.

`LARAVEL003` reports C# LINQ query expressions as errors and asks for method syntax. Generated code is not analyzed. Consumers can opt out by setting
`dotnet_diagnostic.LARAVEL003.severity = none` in their own `.editorconfig`.

Tests live in `Laravel.Tests/`. See [agent guidance](AGENTS.md) for maintenance constraints.

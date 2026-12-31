# Dependencies

Add a dependency only when its value outweighs its maintenance and supply-chain costs.

Existing framework and standard-library facilities avoid introducing another package to audit, update, and debug.

**Rules:**

- Prefer existing framework facilities and then the standard library when either fits the required contract.
- Explain the need for a new dependency in the pull request.
- Pin NuGet versions in [Directory.Packages.props](../../../Directory.Packages.props). Add a `PackageReference` only to the `.csproj` that uses the package.
  Keep local .NET tools in the [tool manifest](../../../.config/dotnet-tools.json). Avoid floating versions. The repository permits lockfiles.
- Check the [package contents](../../../src/LaraSharp/LaraSharp.csproj) when changing project references. Keep Roslyn extensions under `analyzers/dotnet/cs`
  and the GitHub executable, examples, and test assemblies outside the framework package.
- Remove a dependency when its last consumer is removed.
- Apply [dependency licensing](./dependency-licensing.md) to the full resolved tree.

**Example:** Use ASP.NET Core's existing dependency injection and routing facilities instead of adding a second container or router without a concrete need.

> Severity for plan review: **WARN**.

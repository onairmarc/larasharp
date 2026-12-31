# Technology stack

Use this page for LaraSharp versions. Update it when the project files or [central package versions](../../Directory.Packages.props) change.
[Shared build settings](../../Directory.Build.props) apply unless a project overrides them. [NuGet.Config](../../NuGet.Config) defines package sources.

## Runtime and framework

| Technology   | Constraint                                                     | Role                                       |
|--------------|----------------------------------------------------------------|--------------------------------------------|
| .NET SDK     | `11.0.x` in [CI](../../.github/workflows/ci.yml)             | Build the solution |
| .NET         | `net11.0`                                                      | Library, examples, tooling, and tests |
| .NET Standard | `netstandard2.0` | Analyzer and generator assemblies |
| C#           | `latest` for the library; `preview` in shared build properties | Implementation language                    |
| ASP.NET Core | `Microsoft.AspNetCore.App` framework reference                 | Native hosting and routing                 |
| Roslyn | `Microsoft.CodeAnalysis.CSharp` `5.9.0` | Compile-time diagnostics and registry generation |
| EF Core SQLite | `9.0.21` | SQLite operations outside the LaraSharp migration runner |
| Pomelo.EntityFrameworkCore.MySql | `9.0.0` | Built-in MySQL migration support |

## Integrations and diagnostics

- The [MySQL test fixture](../../tests/LaraSharp.Tests/TestSupport/MySqlTestServer.cs) uses Docker with `mysql:8.0` unless `LARAVEL_TEST_MYSQL` selects a disposable server.
- [GitHub tooling](../../src/LaraSharp.Tools/LaraSharp.Tools.csproj) uses Octokit `14.0.0`, Octokit.GraphQL `0.4.0-beta`, and JsonSchema.Net `8.0.5`.
- The ASP.NET Core host configures providers and destinations for [structured logging](./policies/structured-logging.md) through `Microsoft.Extensions.Logging`.

## Quality tooling

| Technology                     | Version or command                      | Role                                                           |
|--------------------------------|-----------------------------------------|----------------------------------------------------------------|
| xUnit v3                       | `3.2.2`                                 | Test framework                                                 |
| Microsoft.NET.Test.Sdk         | `18.11.0`                               | Test tooling                                                   |
| ASP.NET Core TestHost          | `10.0.15`                               | Host-backed tests                                              |
| C# compiler and .NET analyzers | `dotnet build LaraSharp.sln --no-restore` | Required [static analysis](./policies/static-analysis.md)      |
| dotnet format                  | `dotnet format LaraSharp.sln`             | [CI-only formatting policy](./policies/formatter-authority.md) |

`Directory.Packages.props` lists centrally managed versions, but a version entry alone does not mean a project references that package.

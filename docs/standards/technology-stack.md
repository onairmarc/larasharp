# Technology stack

Link here for LaraSharp versions. Update this page when the following sources change:

- [LaraSharp.sln](../../LaraSharp.sln) lists six projects under [src/](../../src/) and two under [tests/](../../tests/). Each `.csproj` selects its target
  framework, project references, and packages. [Shared build settings](../../Directory.Build.props) apply unless a project overrides them.
- [Directory.Packages.props](../../Directory.Packages.props) sets package versions. [NuGet.Config](../../NuGet.Config) defines sources. No NuGet lockfile is
  checked in. Use the [dependency inventory command](./policies/dependency-licensing.md) to see the versions resolved for each project.
- [CI](../../.github/workflows/ci-framework.yml) selects the .NET SDK and MySQL image. The [local tool manifest](../../.config/dotnet-tools.json) pins the EF CLI.
- [Qlty CI](../../.github/workflows/ci-qlty.yml) runs JetBrains CleanupCode in an isolated .NET 10 SDK because the tool targets .NET 10 and can select newer
  runtimes from a shared installation. Keep its version in sync with [the CleanupCode plugin](../../.qlty/qlty.toml).

The [marketing site](../../site/README.md) has no build manifest yet. The solution commands below cover the .NET projects only.

## Runtime and framework

| Technology   | Constraint                                                     | Role                                       |
|--------------|----------------------------------------------------------------|--------------------------------------------|
| .NET SDK     | `11.0.x` in [CI](../../.github/workflows/ci-framework.yml)             | Build the solution |
| .NET         | `net11.0`                                                      | Library, examples, tooling, and tests |
| .NET Standard | `netstandard2.0` | Analyzer and generator assemblies |
| C#           | `latest` for the library; `preview` in shared build properties | Implementation language                    |
| ASP.NET Core | `Microsoft.AspNetCore.App` framework reference                 | Native hosting and routing                 |
| Roslyn | `Microsoft.CodeAnalysis.CSharp` `5.9.0` | Compile-time diagnostics and registry generation |
| EF Core SQLite | `9.0.21` | SQLite operations outside the LaraSharp migration runner |
| EF Core Design and `dotnet-ef` | `9.0.21` | Native EF design-time tooling, separate from the LaraSharp migration runner |
| Pomelo.EntityFrameworkCore.MySql | `9.0.0` | Built-in MySQL migration support |

## Platform and integrations

- The [MySQL test fixture](../../tests/LaraSharp.Tests/TestSupport/MySqlTestServer.cs) uses Docker with `mysql:8.0` unless `LARAVEL_TEST_MYSQL` selects a
  disposable server.
- [GitHub tooling](../../src/LaraSharp.Tools/LaraSharp.Tools.csproj) uses Octokit `14.0.0`, Octokit.GraphQL `0.4.0-beta`, and JsonSchema.Net `8.0.5`.

## Observability

Both the framework and GitHub tooling use `Microsoft.Extensions.Logging`. The ASP.NET Core host chooses its providers and destinations. The
[GitHub executable](../../src/LaraSharp.Tools/Program.cs) uses `AddSimpleConsole()` so the workflow captures events in the job output. See
[structured logging](./policies/structured-logging.md) for correlation fields and failure diagnosis.

## Quality tooling

| Technology                     | Version or command                      | Role                                                           |
|--------------------------------|-----------------------------------------|----------------------------------------------------------------|
| xUnit v3                       | `3.2.2`                                 | Test framework                                                 |
| xUnit Visual Studio runner     | `4.0.1`                                 | Test discovery and execution in both suites                     |
| Microsoft.NET.Test.Sdk         | `18.11.0`                               | Test tooling                                                   |
| ASP.NET Core TestHost          | `10.0.15`                               | Host-backed tests                                              |
| C# compiler and .NET analyzers | `dotnet build LaraSharp.sln --no-restore` | Required [static analysis](./policies/static-analysis.md)      |
| dotnet format                  | `dotnet format LaraSharp.sln`             | [CI-only formatting policy](./policies/formatter-authority.md) |

Run commands from the repository root. See [static analysis](./policies/static-analysis.md) for restore and build requirements and
[testing](./policies/testing.md) for the framework and tooling commands. CI owns formatting. The framework and tooling workflows select suites by
[changed paths](./policies/version-control.md).

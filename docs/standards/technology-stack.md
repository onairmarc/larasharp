# Technology stack

The project files and `Directory.Packages.props` are authoritative for framework targets and package versions. `Directory.Build.props` defines shared build
settings; `NuGet.Config` defines package sources.

## Runtime and framework

| Technology   | Constraint                                                     | Role                                       |
|--------------|----------------------------------------------------------------|--------------------------------------------|
| .NET         | `net11.0`                                                      | Target framework for the library and tests |
| C#           | `latest` for the library; `preview` in shared build properties | Implementation language                    |
| ASP.NET Core | `Microsoft.AspNetCore.App` framework reference                 | Native hosting and routing                 |

## Quality tooling

| Technology                     | Version or command                      | Role                                                           |
|--------------------------------|-----------------------------------------|----------------------------------------------------------------|
| xUnit v3                       | `3.2.2`                                 | Test framework                                                 |
| Microsoft.NET.Test.Sdk         | `18.11.0`                               | Test tooling                                                   |
| ASP.NET Core TestHost          | `10.0.15`                               | Host-backed tests                                              |
| C# compiler and .NET analyzers | `dotnet build Laravel.sln --no-restore` | Required [static analysis](./policies/static-analysis.md)      |
| dotnet format                  | `dotnet format Laravel.sln`             | [CI-only formatting policy](./policies/formatter-authority.md) |

`Directory.Packages.props` lists centrally managed versions, but a version entry alone does not mean a project references that package.

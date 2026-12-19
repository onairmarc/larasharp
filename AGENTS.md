# Agent guidance

Laravel for C# brings Laravel concepts to idiomatic C# and native ASP.NET Core. Preserve native ASP.NET Core hosting and routing.

Before working with a plan, read the [planning lifecycle](docs/_planning/README.md). Before changing code, read the mandatory policies in the
[policy index](docs/standards/policies.md), then the policies relevant to the change.

## References

| Work | Read |
| --- | --- |
| Library and routing | [Library guidance](Laravel/AGENTS.md) |
| Style analyzers | [Analyzer guidance](Laravel.Analyzers/AGENTS.md) |
| GitHub tooling | [Tool guidance](tools/LaraSharp.Tools/AGENTS.md) |
| Versions and tooling | [Technology stack](docs/standards/technology-stack.md) |
| Architectural decisions | [Decision guide](docs/standards/decisions/README.md) |
| Terminology | [Glossary](docs/standards/glossary.md) |
| Logging and diagnostics | [Structured logging](docs/standards/policies/structured-logging.md) |
| Tests | [Testing](docs/standards/policies/testing.md), [performance](docs/standards/policies/test-suite-performance.md), and [xUnit theories](docs/standards/policies/xunit-theories.md) |
| Shared mutable state | [Thread safety](docs/standards/policies/shared-state-thread-safety.md) |
| Domain-module boundaries | [Module isolation](docs/standards/policies/module-isolation.md) |
| Cache and lock keys | [Cache key naming](docs/standards/policies/cache-key-naming.md) |

## Commands

| Task | Command | Agent use |
| --- | --- | --- |
| Restore | `dotnet restore Laravel.sln` | Allowed |
| Build and static analysis | `dotnet build Laravel.sln --no-restore` | Required |
| Test | `dotnet test Laravel.Tests/Laravel.Tests.csproj` | Required |
| Formatting | `dotnet format Laravel.sln` | Never run; CI owns formatting in every mode |

Fix test and analysis failures at their root cause. Do not suppress diagnostics or skip tests. Use structured logging, protect domain-module data through its
owner's service, and review dependency licenses throughout the resolved tree.

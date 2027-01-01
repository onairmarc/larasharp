# Agent guidance

LaraSharp brings Laravel concepts to idiomatic C#. Preserve native ASP.NET Core hosting and routing.

Keep nearly all implementation in the three projects shipped in the `LaraSharp` package: `LaraSharp` (framework), `LaraSharp.Analyzers` (style diagnostics), and
`LaraSharp.Generators` (source generation and related diagnostics). Use `LaraSharp.ExampleApp` to verify the application developer experience and
`LaraSharp.ExamplePackage` to verify the package author experience. Never define framework types in either example.

Follow Laravel's directory conventions for each file's role. Use PascalCase for C# filenames and directories. Match each namespace to the project's root
namespace plus the directory path, as in `Http/Controllers/UsersController.cs` → `LaraSharp.ExampleApp.Http.Controllers`.

Name APIs by intent: `With*` configures a framework capability on `ApplicationBuilder`, `Add*` registers an individual service or resource, and `Use*`
configures middleware or request pipeline behavior. Follow native conventions when calling ASP.NET Core or EF Core APIs.

Before working with a plan, read the [planning lifecycle](docs/_planning/README.md). For every task, read the mandatory policies in the
[policy index](docs/standards/policies.md), then the policies relevant to the change.

## Documentation placement

Write public documentation for application and package developers in [docs/public/](docs/public/). Docusaurus loads documentation pages only from this
directory. When writing, organizing, or reviewing pages, follow the [public documentation guide](docs/standards/policies/documentation.md#public-documentation)
for topic placement, Laravel-style explanations, and verified C# examples. Keep the [Docusaurus configuration](site_docs/docusaurus.config.ts) and theme in
`site_docs/`. Reserve `site/` for the marketing site.

Keep contributor guidance in each module's `README.md`, standards in `docs/standards/`, and plans in `docs/_planning/`.

## Reference files

| Work | Read |
| --- | --- |
| Standards and review severity | [Policy index](docs/standards/policies.md) |
| Library, routing, and migrations | [Library guidance](src/LaraSharp/AGENTS.md) |
| Generated registries and duplicate middleware | [Generator guidance](src/LaraSharp.Generators/AGENTS.md) |
| Style analyzers | [Analyzer guidance](src/LaraSharp.Analyzers/AGENTS.md) |
| Example app and package | [App guidance](src/LaraSharp.ExampleApp/AGENTS.md) and [package guidance](src/LaraSharp.ExamplePackage/AGENTS.md) |
| Code comments | [Code comments](docs/standards/policies/code-comments.md) |
| GitHub tooling | [Tool guidance](src/LaraSharp.Tools/AGENTS.md) |
| Versions and tooling | [Technology stack](docs/standards/technology-stack.md) |
| Architectural decisions | [Decision guide](docs/standards/decisions/README.md) |
| Terminology | [Glossary](docs/standards/glossary.md) |
| Logging and diagnostics | [Structured logging](docs/standards/policies/structured-logging.md) |
| Tests | [Testing](docs/standards/policies/testing.md) and [xUnit theories](docs/standards/policies/xunit-theories.md) |
| Fixtures and test cost | [Test suite performance](docs/standards/policies/test-suite-performance.md) |
| Shared mutable state | [Thread safety](docs/standards/policies/shared-state-thread-safety.md) |
| Coordination across processes | [Concurrency guards](docs/standards/policies/concurrency-guards.md) |
| Domain-module boundaries | [Module isolation](docs/standards/policies/module-isolation.md) |
| Cache and lock keys | [Cache key naming](docs/standards/policies/cache-key-naming.md) |

## Commands

| Task | Command | Agent use |
| --- | --- | --- |
| Restore | `dotnet restore LaraSharp.sln` | Allowed |
| Build and static analysis | `dotnet build LaraSharp.sln --no-restore` | Required |
| Test | `dotnet test tests/LaraSharp.Tests/LaraSharp.Tests.csproj` | Required |
| GitHub tooling tests | `dotnet test tests/LaraSharp.Tools.Tests/LaraSharp.Tools.Tests.csproj` | For tooling changes |
| Formatting | `dotnet format LaraSharp.sln` | Never run; CI owns formatting in every mode |

Start Docker or configure a [disposable MySQL server](README.md#contributing) before framework tests. Fix test and
[analysis](docs/standards/policies/static-analysis.md) failures at their source. Never suppress diagnostics or skip tests.
[CI owns all formatting and style linting](docs/standards/policies/formatter-authority.md), including check and dry-run modes.

## Rules for changes

- Follow [port guidance](docs/standards/policies/port-guidance.md) when adapting upstream behavior. Keep lasting project knowledge in maintained guides.
- Use structured logging through `Microsoft.Extensions.Logging`. Access another domain’s data through its owner’s service.
- Keep pure tests outside expensive fixtures. Share recurring setup through [test helpers](docs/standards/policies/test-helper-classes.md).
- Review [licenses](docs/standards/policies/dependency-licensing.md) throughout the resolved tree. The Encore Digital Group exemption covers its own packages.
  Forbidden third-party licenses stop work without override.

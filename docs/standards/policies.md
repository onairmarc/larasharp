# Policies

Read the mandatory policies for every change, then open the task-specific policies that apply. See the [glossary](./glossary.md) for project terms.

## Mandatory policies (always read)

| Policy                                                     | Why                                                   |
|------------------------------------------------------------|-------------------------------------------------------|
| [Code comments](./policies/code-comments.md)               | Keep comments useful and maintainable.                |
| [Code style](./policies/code-style.md)                     | Follow the project's C# style.                        |
| [Port guidance](./policies/port-guidance.md)               | Adapt Laravel concepts to native C# and ASP.NET Core. |
| [Simplicity first](./policies/simplicity-first.md)         | Avoid unnecessary indirection.                        |
| [Version control](./policies/version-control.md)           | Keep changes reviewable.                              |
| [Documentation](./policies/documentation.md)               | Keep guidance accurate.                               |
| [Thread safety](./policies/shared-state-thread-safety.md)  | Every C# change can introduce shared mutable state.   |
| [Static analysis](./policies/static-analysis.md)           | Run and fix compiler and analyzer checks.             |
| [Formatter authority](./policies/formatter-authority.md)   | Keep formatting tools under CI authority.             |
| [Naming and casing](./policies/naming-and-casing.md)       | Keep identifiers consistent.                          |
| [Strong typing](./policies/strong-typing.md)               | Keep contracts explicit.                              |
| [Testing](./policies/testing.md)                           | Cover and verify behavior.                            |
| [Dependency licensing](./policies/dependency-licensing.md) | Protect the project from forbidden licenses.          |

## Code style and structure

| Policy                                                                     | Severity |
|----------------------------------------------------------------------------|----------|
| [Code comments](./policies/code-comments.md)                               | BLOCK    |
| [Code style](./policies/code-style.md)                                     | BLOCK    |
| [Port guidance](./policies/port-guidance.md)                               | BLOCK    |
| [Static analysis](./policies/static-analysis.md)                           | BLOCK    |
| [Formatter authority](./policies/formatter-authority.md)                   | BLOCK    |
| [Naming and casing](./policies/naming-and-casing.md)                       | BLOCK    |
| [Simplicity first](./policies/simplicity-first.md)                         | WARN     |
| [Canonical methods](./policies/canonical-methods.md)                       | BLOCK    |
| [Forwarding and compatibility](./policies/forwarding-and-compatibility.md) | WARN     |
| [No magic values](./policies/no-magic-values.md)                           | WARN     |
| [Strong typing](./policies/strong-typing.md)                               | BLOCK    |
| [Immutable value types](./policies/immutable-value-types.md)               | WARN     |

## Data, configuration, and module boundaries

| Policy                                                       | Severity |
|--------------------------------------------------------------|----------|
| [Data access](./policies/data-access.md)                     | BLOCK    |
| [Schema migrations](./policies/schema-migrations.md)         | WARN     |
| [Data transfer objects](./policies/data-transfer-objects.md) | WARN     |
| [Configuration access](./policies/configuration-access.md)   | BLOCK    |
| [Typed config objects](./policies/typed-config-objects.md)   | BLOCK    |
| [Module isolation](./policies/module-isolation.md)           | BLOCK    |

## Logging, errors, and validation

| Policy                                                 | Severity |
|--------------------------------------------------------|----------|
| [Structured logging](./policies/structured-logging.md) | BLOCK    |
| [Error handling](./policies/error-handling.md)         | BLOCK    |
| [Input validation](./policies/input-validation.md)     | WARN     |

## Concurrency and background work

| Policy                                                    | Severity |
|-----------------------------------------------------------|----------|
| [Concurrency guards](./policies/concurrency-guards.md)    | WARN     |
| [Thread safety](./policies/shared-state-thread-safety.md) | BLOCK    |
| [Background jobs](./policies/background-jobs.md)          | WARN     |
| [Cache key naming](./policies/cache-key-naming.md)        | WARN     |

## Testing and documentation

| Policy                                                         | Severity |
|----------------------------------------------------------------|----------|
| [Testing](./policies/testing.md)                               | BLOCK    |
| [xUnit theories](./policies/xunit-theories.md)                 | BLOCK    |
| [Test suite performance](./policies/test-suite-performance.md) | BLOCK    |
| [Test data factories](./policies/test-data-factories.md)       | BLOCK    |
| [Test helper classes](./policies/test-helper-classes.md)       | BLOCK    |
| [Documentation](./policies/documentation.md)                   | BLOCK    |

## Dependencies and version control

| Policy                                                     | Severity |
|------------------------------------------------------------|----------|
| [Dependencies](./policies/dependencies.md)                 | WARN     |
| [Dependency licensing](./policies/dependency-licensing.md) | BLOCK    |
| [Version control](./policies/version-control.md)           | WARN     |

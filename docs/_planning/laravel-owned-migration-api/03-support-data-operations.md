# Support data and execution operations

## Dependencies

**Blocked by:** 02-support-schema-operations.md

**Blocks:** 04-support-declaration-forms.md, 07-audit-changes.md

## Context

Laravel migrations can use every pinned built-in insert, update, delete-data, SQL/script, connection callback, conditional, and inspection path through the owned
coordinator and native FluentMigrator 8.0.1. Follow repository C# naming, strong typing, data-access, error-handling, thread-safety, and structured logging rules.
Use xUnit v3 in `Laravel.Tests/` and existing `TestSupport/`; move file-level helpers from changed test files into named support types. Do not run a formatter,
skip tests, suppress diagnostics, or create ADRs.

## Owned master-plan scope

Slice 3 steps 1–3; data, execution, and conditional parts of Full pinned migration operations and associated tests and documentation.

## Delivery constraints

Reproduce these verbatim — they bind the implementing agent:

- **Vertical slice.** This unit of work cuts through every layer it touches — schema, domain, service, transport, UI — and ends with that behavior wired up and
  observable. Nothing is left registered, injected, or created but uncalled, and wiring is never deferred to a later unit.
- **In place, on the current branch — unless it is main.** Before the first change, run `git rev-parse --abbrev-ref HEAD` to read the branch actually checked out; never
  assume from memory or from this document. If it is not the repository's main branch, work in place on it. If it is main, run `git checkout -b <descriptive-branch-name>`
  first and work on that new branch. Either way, do not switch to an existing branch, merge, or use a git worktree.
- **Repository-native verification.** Use the project's own test framework and runner command (`dotnet test Laravel.Tests/Laravel.Tests.csproj`) with its existing test
  directories, base classes, and factories. Run the suite scoped to the module (s) this unit touched — never the whole-repo suite; run each touched module's suite
  separately when the work spans several — and keep the runner's parallel flag. Do not write throwaway driver scripts, scratch runners, sandbox projects, or bespoke
  assertion helpers.

Also identify the main branch with `git symbolic-ref --short refs/remotes/origin/HEAD`, falling back to `main`, then `master`; stop on detached HEAD.

## Plan-file deletion

Preserve this plan directory throughout your work. Do not delete, move, rename, stage for deletion, or restore a plan file or sub-plan file. Only the agent running
`plan-execute` may delete the consumed plan directory after every sub-plan succeeds and the repository's planning-lifecycle policy permits deletion.

## Contracts

The pinned contract is [FluentMigrator 8.0.1 source](https://github.com/fluentmigrator/fluentmigrator/tree/v8.0.1/src), especially
`src/FluentMigrator.Abstractions/Builders/`, `MigrationBase`, and `Migration`. Each public root, overload, stage, and option has an owned equivalent exposing
only Laravel and .NET types. Forward calls exactly once to typed native builders, translating arguments, return stages, enums, exceptions, and metadata without
generating SQL. No FluentMigrator types in public migration or configuration signatures.

`Insert` and `Update` cover built-in row, set, filter, and schema options with native value and null semantics. Data-delete covers every native option. `Execute`
covers SQL, parameter-substitution overloads, files, embedded resources, and typed connection/transaction callbacks. Script-text substitution is not database
parameter binding; application values entering SQL must use parameters through a typed connection callback, following `docs/standards/policies/data-access.md`.
`IfDatabase` covers database-name and predicate conditions, nested roots, and delegated actions at the native expression-collection/execution stage.
Embedded-resource lookup uses the application migration's original type and assembly, not the bridge assembly.

Extend the checked-in reflection parity inventory to record each native member, owned equivalent, and native target. Fail for unmapped pinned built-ins, missing
overloads, or leaked native public signatures. Exclude arbitrary third-party extensions, not individual inconvenient built-ins. Do not add dynamic invocation,
runtime code generation, copied third-party source, or a second runtime behavior engine.

## Failure behavior

Propagate callback, missing/ambiguous resource, generator, SQL, and cleanup errors without false success. Preserve native transactional rollback and
nontransactional partial effects; failed migrations do not acquire a success history entry. Keep execution and disposal inside the existing coordinator lease,
preserve operation plus cleanup errors, and report failures once without SQL, credentials, or exception text.

## Steps

1. Complete Laravel-owned `Insert`, `Update`, data-delete, `Execute`, and `IfDatabase` roots and nested stages under `Laravel/Database/`. Preserve every pinned
   overload, script parameter-substitution behavior, database predicates, native transaction/connection callback, and when native expressions execute. Expose only
   Laravel and .NET types, delegate to native objects internally, and preserve native execution errors. Document text substitution as distinct from bound parameters.
2. Extend the parity inventory and focused xUnit tests for each overload, null/value behavior, conditional true/false branch, SQL and script execution, embedded
   resource lookup, and connection callback. Embedded resources must resolve from the application migration's assembly, not the framework bridge assembly; test both
   partial-name success and missing/ambiguous resources against native semantics. Use parameterized ADO.NET commands when values enter SQL. Test missing scripts,
   callback exceptions, native execution failure, transactional rollback, nontransactional partial changes, and history outcomes on real SQLite.
3. Reuse existing test-support patterns and isolated databases; do not introduce a standalone test application or bespoke runner. Update the library README with safe
   SQL and script usage, callback lifetime, and native synchronous execution. Run the test project and build commands below.

## Verification

Run `dotnet test Laravel.Tests/Laravel.Tests.csproj` and `dotnet build Laravel.sln --no-restore`. The baseline smell in package registration belongs to Slice 1;
none is assigned to this slice.

## Documentation

Update `Laravel/README.md` with safe SQL and script usage, the difference between text substitution and bound parameters, callback lifetime, and synchronous
native execution.

## Acceptance Criteria

- All pinned data, script, execution, conditional, and inspection overloads are mapped and usable through Laravel-owned types.
- Focused SQLite tests prove timing, parameter safety, errors, transactions, partial effects, and history; the test project and build pass.

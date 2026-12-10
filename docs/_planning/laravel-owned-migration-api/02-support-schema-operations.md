# Support schema operations

## Dependencies

**Blocked by:** 01-run-owned-migrations.md

**Blocks:** 03-support-data-operations.md, 07-audit-changes.md

## Context

Laravel migration classes can express every pinned schema, column, constraint, index, sequence, rename, and schema-inspection operation through the existing owned
runner and coordinator. Follow repository C# naming, strong typing, native DI, thread-safety, data access, structured logging, and test policies. Keep tests in
`Laravel.Tests/`, use xUnit v3 and existing `TestSupport/`, and move file-level helpers in changed tests to cohesive named types. No formatters, suppressed
diagnostics, skipped tests, or ADRs.

## Owned master-plan scope

Slice 2 steps 1–4; schema portions of Full pinned migration operations, Tests, and Documentation updates.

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

The authoritative pinned contract is [FluentMigrator 8.0.1 source](https://github.com/fluentmigrator/fluentmigrator/tree/v8.0.1/src), especially
`src/FluentMigrator.Abstractions/Builders/`, `MigrationBase`, and `Migration`. Every public root, overload, fluent stage, and option has an equivalent Laravel-owned
signature. Use Laravel-owned interfaces and enums or .NET types; never expose a FluentMigrator namespace, base class, generic argument, attribute, callback, return
type, or property through migration or configuration APIs. Internal adapters hold native typed builders and forward each call exactly once, translating arguments,
return stages, enums, exceptions, and metadata without emitting provider SQL.

`Create` includes schemas, tables and columns, named and convention-named primary keys, unique constraints, foreign keys, indexes, and sequences. `Alter`, `Rename`,
and `Delete` cover tables, columns, defaults, keys, constraints, indexes, schemas, and sequences with built-in schema and existence options. Preserve staged column
type, length, precision, nullability, identity, default, description, foreign-key, cascade, and index-order options. `Schema` covers all built-in schema, table,
column, index, constraint, and sequence existence checks at the same native execution stage.

Build a checked-in mapping inventory in tests, not a second runtime engine. Record each reachable pinned public member and overload, its Laravel equivalent and
native target. A reflection-based xUnit parity test must fail for unmapped members, missing overloads, or leaked FluentMigrator public signatures. Exclude arbitrary
third-party extensions, not inconvenient built-ins. No dynamic invocation, runtime code generation, or copying third-party source.

## Failure behavior

Preserve statement order, database-specific support, native exceptions, transaction and partial-effect semantics. Propagate malformed names, invalid combinations,
generator and provider failures, and rollback failures without false success history. Do not infer SQLite limitations for another provider. Avoid wrapper SQL
interpolation of application values. Keep execution, expression collection, and scoped disposal under the existing coordinator lease; retain operation and cleanup
errors. Commands and startup report once without SQL, credentials, or exception text.

## Steps

1. Complete the `Create`, `Alter`, `Rename`, `Delete`, and `Schema` roots and staged typed contracts under `Laravel/Database/`, including every pinned overload and
   option identified in the architecture inventory. Directly delegate to the matching native builder and preserve statement order, database-specific support, and
   exception behavior. Do not infer SQLite limitations for another provider.
2. Add the pinned-member mapping inventory and reflection parity checks in `Laravel.Tests/`. Cover every root, stage, overload, and native/Laravel type mapping for
   this slice; test signatures for leaked FluentMigrator types. Add real SQLite tests for supported create, alter, drop, rename, default, identity, index, constraint,
   inspection, and reversal paths. For operations unsupported by SQLite, verify delegation and native provider errors with existing MySQL and PostgreSQL test runner
   dependencies; distinguish SQL-generation/adapter tests from a live database test. Do not claim live support for an untested provider.
3. Test malformed names, invalid combinations, generator failure, unsupported provider operations, failure without false history, and rollback failure. Check that
   callbacks are invoked once and that user values do not become SQL text through wrapper interpolation.
4. Update `Laravel/README.md` with public schema examples, documented provider restrictions, and data-loss behavior. Rerun the native integration and owned discovery
   regression tests, the test project, and build commands below.

## Verification

Rerun the native integration and owned discovery regression tests, `dotnet test Laravel.Tests/Laravel.Tests.csproj`, and `dotnet build Laravel.sln --no-restore`.
Use isolated SQLite databases. The baseline smell in package registration belongs to Slice 1; none is assigned to this slice. Do not claim live non-SQLite support from
dialect-only checks.

## Documentation

Update `Laravel/README.md` with public schema examples, documented provider restrictions, and data-loss behavior.

## Acceptance Criteria

- Each pinned schema root and stage has a typed owned equivalent, native forwarding, and parity inventory entry.
- Focused real SQLite and provider-dialect tests prove behavior and failures without false history; the test project and required build pass.

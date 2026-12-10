# Verify operational paths and complete parity

## Dependencies

**Blocked by:** 05-publish-package-migrations.md

**Blocks:** 07-audit-changes.md

## Context

Application migration declarations and provider/discovery setup no longer require FluentMigrator types. Commands, opted-in startup, and explicit coordinator
calls use the same Laravel-owned migration set. Retain native ASP.NET Core hosting and routing, scoped DI, provider lifecycle, locks, transaction semantics, and
native FluentMigrator execution. Follow repository C# naming, strong typing, thread-safety, data-access, structured logging, and xUnit policies. Do not run
formatters, skip tests, suppress diagnostics, or create ADRs.

## Owned master-plan scope

Slice 5 steps 1–5; verification of the already-replaced public configuration, operational-path coverage, complete parity gate, and associated documentation.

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

Slice 1 replaces the public `Action<IMigrationRunnerBuilder>` callback directly with `Action<MigrationOptions>? configureMigrations` on `WithDatabase<TContext>`
and migrates all controlled callers and meaningful tests. There is no temporary API or public compatibility path. `MigrationOptions` exposes `ScanAssemblyContaining<TMigration>()`,
`AddMigration<TMigration>()`, `UseProvider(IMigrationProvider provider, string connectionString)`, and a reserved `EnableAutomaticDiscovery()` that always throws
descriptive `NotImplementedException`. `IMigrationProvider.Configure(IServiceCollection services, string connectionString)` exposes only Laravel and .NET types;
each adapter registers exactly one matching native processor and generator. SQLite is built in; do not bundle MySQL, PostgreSQL, SQL Server, or Oracle runtime
providers. Empty connection, duplicate provider, invalid assembly, and inconsistent setup fail. The default SQLite connection is
`ConnectionStrings:DefaultConnection`; no implicit assembly scan. An EF provider callback without migration configuration retains no-runner behavior.

Register application database and migrations and package migrations and publication sources in explicitly selected Laravel service providers' `Register`.
`WithProvider<T>()` invokes `Register` immediately; `Boot` runs in selection order after host build and before route mapping. Migration commands and opted-in
startup execute after boot via the coordinator, not in `Register` or `Boot`; `migrate:publish` does not build or boot the host. Freeze migration options after
configuration and snapshot package registration after all selected providers register; test provider selection in either order.

FluentMigrator 8.0.1 owns execution, SQL generation, numeric `migrations` history, transactions, order, and rollback; it is not Laravel PHP history. A retained
`migration_identities` reservation maps each numeric version to stable origin and migration ID. Package types do not execute; published source does after rebuild and
application assembly selection. Do not migrate old `VersionInfo` data. The public native runner callback is removed, but native dependencies remain; direct native
DI resolution can deliberately bypass coordinator safety.

Complete the checked-in mapping inventory of every pinned built-in root, overload, fluent stage, and declaration metadata, recording the owned equivalent and native
target. Reflection parity must fail for missing mappings or exposed FluentMigrator types; focused behavior tests remain required. No dynamic invocation, runtime
code generation, or copied third-party source.

## Failure behavior

Keep catalog validation, identity reservation, activation, execution, and scoped disposal inside the coordinator's held lease. Reject duplicate, missing, invalid, or
historically conflicting identities before application schema changes. The F1 guard rejects applied versions absent from discovery before both rollback APIs, leaving
schema and history unchanged; test missing/restored published declarations. Preserve native transaction and nontransactional partial-effect behavior and never record
success after native failure. Report actionable failures once with static structured templates, version and validated identity when available, no exception text,
SQL, or credentials. Preserve original errors for coordinator callers and `CommandApplication.Error`, including operation and cleanup failures. Cancellation and
lease loss are checked before and after synchronous execution; do not claim in-progress interruption.

## Steps

1. Verify Slice 1's directly replaced `WithDatabase` API and migrated controlled callers remain intact. Keep native FluentMigrator dependencies and meaningful native
   integration tests through direct test-only setup; do not expose a native configuration callback or claim Laravel PHP history compatibility.
2. Extend `Laravel.Tests/DatabaseCommandTests.cs` and `Laravel.Tests/MigrationCoordinationTests.cs` to exercise Laravel migrations through command apply/rollback,
   default-off and opted-in startup, explicit coordinator calls, acquisition failure, concurrent lease exclusion, loss/cancellation before and during execution,
   scoped disposal, and combined operation/cleanup failure. Assert provider boot precedes command and startup migration execution; a boot failure prevents runner
   resolution and migration execution and preserves host cleanup failures. Assert no web server starts in command mode and failure prevents startup. Successful apply
   and rollback paths must include published package and application migrations in the same numeric order and perform identity checks inside the held lease.
   Failure-before-run cases must verify that no migration executes.
3. Test a separately authored provider adapter using existing test dependencies: its public implementation contract exposes no FluentMigrator types; its internal
   setup registers one matching native processor and generator. Verify provider setup errors and multiple-provider rejection. Use MySQL and PostgreSQL dialect
   tests only as dialect evidence unless real services are available.
4. Complete the pinned-built-in mapping inventory and parity test; require no missing root, overload, stage, metadata, or exposed FluentMigrator type. Update
   `Laravel/README.md`, `Laravel/AGENTS.md`, `Laravel.ExampleApp/README.md`, root `README.md`, and `docs/standards/glossary.md` with conversion instructions,
   native numeric history behavior, provider adapter responsibilities, limitations, and recovery. Do not claim that an old `VersionInfo` table is migrated.
   Do not create ADRs or link durable docs to this plan.
5. Run `dotnet test Laravel.Tests/Laravel.Tests.csproj` and `dotnet build Laravel.sln --no-restore`. Verify the example migration command and rollback against an
   isolated SQLite database using the example's documented configuration; preserve the working tree and do not create a scratch application.

## Verification

Run `dotnet test Laravel.Tests/Laravel.Tests.csproj` and `dotnet build Laravel.sln --no-restore`. Use xUnit v3, existing `Laravel.Tests/TestSupport/`, and
isolated SQLite; use hosts only for command, startup, and lease boundaries. Move file-level helpers in changed tests into named support types. The baseline smell in
package registration belongs to Slice 1; none is assigned to this slice.

## Documentation

Update `Laravel/README.md`, `Laravel/AGENTS.md`, `Laravel.ExampleApp/README.md`, root `README.md`, and `docs/standards/glossary.md` with conversion instructions,
provider adapters, Laravel provider `Register` and `Boot` timing, numeric history, limitations, and recovery. Show an explicit adapter; explain that only SQLite is
live-tested and provider operations, transaction guarantees, and integration verification belong to each provider. For identity conflicts, instruct operators to stop
writers, back up, inspect native history and reservations against deployed declarations, restore missing declarations, and use a verified database-specific recovery
procedure rather than deleting history or reservations.

## Acceptance Criteria

- All application-facing migration/provider signatures are Laravel-owned; the native callback was replaced in Slice 1 without a temporary compatibility path.
- Commands, startup, explicit coordinator, lock, cancellation, disposal, identity, and provider-extension cases pass with the pinned parity suite and required build.

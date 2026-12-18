# Ship package-owned migrations

## Dependencies

**Blocked by:** 01-register-package-contexts.md

**Blocks:** 03-audit-changes.md

## Context

Let an explicitly selected LaraSharp package register its own EF Core context against the host's configured database. Package authors write one versioned
migration sequence using the existing `Laravel.Database` DSL and ship it with their context. The same authored migrations execute on SQLite and Pomelo MySQL
through native EF operations. EF loads migrations from the package assembly when a host developer explicitly runs `dotnet ef`; it does not copy migration
source into the host. Runtime and design-time contexts use the same provider, database, migration assembly, and isolated history. Installing a package alone
does not select it, and host startup does not automatically execute migrations.

Observable result: the example host resolves the selected package context and `dotnet ef` applies package-owned migrations independently of the host.

Project rules: preserve native ASP.NET Core and EF contracts; use structured logging only at the existing owning boundary; propagate errors; use xUnit v3 and
named shared test helpers; protect shared mutable state; scaffold schema changes through native EF tooling and test reversals; verify full resolved dependency
licenses before adding any package. Fix build and test failures without suppressions. CI owns formatting; never run a formatter or style linter. Update affected
documentation in the same slice; do not create ADRs. Cross-module persistence stays within its owner's context.

## Owned master-plan scope

- `## Architecture` → `### EF tooling and package-owned artifacts`: package ownership, design-time tooling, historical models, snapshot, and proof.
- `## Implementation steps` → `### Slice 2 — package authors ship EF migrations and hosts run them explicitly`: observable result, examples, and steps 1–6,
  including the performance note.
- `## Migration`, `## Tests`, and `## Documentation updates`: package migration, tooling, and documentation clauses.
- `## Fragility audit report` and `## Out of scope`: applicable failure behavior, disposal boundary, and example migration permissions.

## Contracts

The host calls `WithDatabase<THostContext>`, supplies a reusable provider-and-connection callback via
`WithPackageDatabaseConfiguration(Action<DbContextOptionsBuilder>)`, then selects package providers. A selected provider calls
`WithPackageDatabase<TContext>(string historyTable)` during `Register`. The callback configures the same provider and connection as the host without host-only
compiled models, seeders, or interceptors. The host owns keeping configurations aligned. Native scoped `AddDbContext<TContext>` uses the package context's own
model, its assembly for migrations, and the supplied stable, isolated history table in the default schema. The library preserves provider configuration and
enables `RelationalEventId.PendingModelChangesWarning`; targeted migrations have different pending-model behavior from migration to latest.

`Laravel.ExamplePackage` owns `ExamplePackageDbContext` and package entities. The implementer may reuse or replace `PackageNote`, the host example model, and
their example migrations rather than introducing a second entity solely to preserve example history. Register the context through the explicitly selected
package provider with history table `__EFMigrationsHistory_ExamplePackage`. Do not retain a separate provider solely for compatibility with disposable examples.
The history name and migration IDs must remain stable after release; changing a history name requires a separate history migration.

Create one reversible package-authored DSL migration sequence in the example package and use the repository-local `dotnet-ef` 9.0.21 tool. Replace or regenerate
existing example migrations when useful. Add a package-specific `IDesignTimeDbContextFactory<ExamplePackageDbContext>` in `Laravel.ExampleApp` that reuses
`ExampleApplication.Configure`, resolves the package context's options from the built host, and transfers host/scope ownership to the returned context. Give the
package context a public, explicit design-time resource-attachment method; do not grant the example app access to package internals. Reject null resources,
repeated attachment, and attachment after disposal without taking ownership of the rejected resources. Runtime DI-created contexts never receive attached
resources. Dispose both when EF disposes the context, including construction-failure cleanup; preserve all errors within those boundaries.
Native EF may mask a migration failure when disposal also fails. Use the existing example factory as the starting point. Document that hosts need an equivalent
design-time factory or another native EF-supported design-time setup; no
automatic tooling discovery is promised.

The package's context assembly is the sole migration source; do not copy migration source to the host or generate a second set. Do not add publication APIs,
automatic adoption or baselining, an assembly scanner, startup DDL, migration orchestration, dependency graph, or cross-context rollback. Existing repository
examples are disposable: the user permits replacing, regenerating, or removing their migrations, IDs, snapshots, schemas, and compatibility. Obtain any
file-deletion confirmation required by the active rules.

Out of scope: combining host and package migrations into one EF context or history; arbitrary cross-context schema customization; separately authored migrations
per provider; silently changing a deployed history table; tracking published copies; and switching an existing database between published and package-loaded
migration ownership. A real existing installation needs a separately reviewed transition. Do not add speculative publication modes or extension points.

Don't add a public contract declaring publication permanently unsupported; a future publication feature must explicitly reconcile existing IDs, history,
and ownership before switching a deployed database.

Use one package-owned, versioned migration sequence and one package-owned snapshot. For the supported example model, review the EF-scaffolded metadata and
maintain a frozen target model for each migration plus a separate current snapshot. Omit provider-specific store types from that metadata; include the MySQL
identity annotation shown by the proof for generated identities. Each released historical model must remain unchanged when the current model or a later
migration changes. Do not call the live context's model builder from historical models or regenerate old targets from the current model. Update the snapshot
for each new version, test the same authored migration classes on both providers, and reject model drift. Do not claim every EF model feature is portable.
Don't put the snapshot in the host or generate it at host build time: EF discovers migrations and snapshot in the same selected assembly, and a current host
model cannot reconstruct historical SQLite rebuild targets. No custom migration service or pending-model warning suppression is needed.

Review evidence: EF 9.0.21 `MigrationsAssembly` discovers both migration classes and the snapshot in the one selected assembly; it doesn't merge a host
snapshot with package migrations. `Migrator.GenerateUpSql` uses the current migration's target model, while `GenerateDownSql` uses the previous migration's
target model. SQLite's migration SQL generator uses that model to rebuild tables. The existing `ExampleDbContextModelSnapshot` and migration designer files
contain SQLite `INTEGER` and `TEXT` types; the existing MySQL test has a separate migration and no snapshot, so it doesn't prove the shared-model design.

Partial proof: `Laravel.ExamplePackage/PortableProofContext.cs` uses one manually authored historical model definition per tested version and a snapshot without
explicit store types. `PackageMetadataProofTests` exercises the same migration classes against SQLite and MySQL, including a populated upgrade, generated
identity values, an enforced check constraint, rollback and reapplication, and drift detection. MySQL identity required the snapshot to contain a
`MySql:ValueGenerationStrategy` identity annotation; SQLite accepted that same snapshot. The focused proof and existing MySQL tests passed together. The proof
also establishes discovery from the package context assembly. The repository-local `dotnet ef` 9.0.21 tool listed both package migrations, generated a SQLite script with
the rebuild, and applied both to a disposable SQLite database; direct inspection showed both history entries and the two tables. The proof factory builds the
example host and derives its SQLite connection string from the host's materialized options; a scoped runtime context and the factory-created context use the
same provider, connection, package assembly, and isolated history. Context tests cover synchronous and asynchronous disposal, both cleanup failures, and exactly-once
resource ownership. This proof is limited to the example's SQLite connection-string configuration; it doesn't establish the planned reusable provider callback,
all construction-failure branches, or that the same metadata technique works for arbitrary model features.
Pomelo 9.0.0 `UseMySql` does not install EF's relational default warning configuration as SQLite does. Explicitly configure
`RelationalEventId.PendingModelChangesWarning` to throw after the package provider callback; the proof verifies drift rejection on both providers with that
setting. EF's pending-model check applies only when migrating to the latest version without an explicit target; targeted migrations have different behavior.

Package migrations derive from `Laravel.Database.Migrations.Migration` and use `Schema`, `Blueprint`, and `TableBlueprint`. Preserve `Schema.NativeBuilder` and
native EF application migrations; provider-specific SQL or annotations in the native escape hatch remain the author's responsibility and do not establish
cross-provider portability. EF may create its history table before evaluating migration operations.
The framework translates supported DSL operations into native EF operations for the active provider; `Id()` already selects its SQLite or MySQL annotation this way.

The example creates its table and adds a nullable column through two reversible migrations and EF's separate history table. No production backfill or adoption
is included. No new environment variables, configuration keys, or CLI flags are introduced.

## Failure behavior

Reject missing host setup or callback, duplicate context or history identity, invalid history names, non-relational or multiple providers, and conflicts before
package DDL. Provider-registration errors pass through `WithProvider` and poison the builder; options callbacks run lazily and fail at context resolution.
Unsupported migration providers fail before package schema operations, although EF may already create history. Provider and EF errors propagate without
translation; no second logging boundary is added. EF owns transaction, connection, DDL, and history behavior; no universal transactional rollback is promised.

The factory preserves construction and cleanup failures within its boundary. Context disposal preserves failures from base, scope, and host disposal and disposes
each resource exactly once. Native EF 9.0.21 `MigrationsOperations.UpdateDatabase` and `ScriptMigration` use synchronous `using` blocks; if the EF operation
and context disposal both throw, C# propagates the disposal exception and can mask the operation exception. The user chose native tooling and accepts that
boundary. Test factory construction and cleanup failures, synchronous and asynchronous disposal, repeated disposal, and dual cleanup failures.

## Delivery constraints

Reproduce these verbatim — they bind the implementing agent:

- **Vertical slice.** This unit of work cuts through every layer it touches — schema, domain, service, transport, UI — and ends with that behavior wired up and
  observable. Nothing is left registered, injected, or created but uncalled, and wiring is never deferred to a later unit.
- **In place, on the current branch — unless it is main.** Before the first change, run `git rev-parse --abbrev-ref HEAD` to read the branch actually checked out;
  never assume from memory or from this document. If it is not the repository's main branch, work in place on it. If it is main, run
  `git checkout -b <descriptive-branch-name>` first and work on that new branch. Either way, do not switch to an existing branch, merge, or use a git worktree.
- **Repository-native verification.** Use the project's own test framework and runner command `dotnet test Laravel.Tests/Laravel.Tests.csproj` with its existing
  test directories, base classes, and factories. Run the suite scoped to the module (s) this unit touched — never the whole-repo suite; run each touched module's
  suite separately when the work spans several — and keep the runner's parallel flag. Do not write throwaway driver scripts, scratch runners, sandbox projects, or
  bespoke assertion helpers.

## Parallel execution

Use parallel agents within this sub-plan when work can be partitioned without overlapping edits. Assign clear ownership, coordinate shared files in the
current working tree, integrate and review their results, and run this sub-plan's verification before proceeding. Never run different sub-plans concurrently
or use worktrees.

## Plan-file deletion

Preserve this plan directory throughout your work. Do not delete, move, rename, stage for deletion, or restore a plan file or sub-plan file. Only the agent running
`plan-execute` may delete the consumed plan directory after every sub-plan succeeds and the repository's planning-lifecycle policy permits deletion.

## Steps

The added table DSL operation is proposed as a typed wrapper around EF's native add-column operation:

```csharp
// In the later package migration:
protected override void Up(Schema schema)
    => schema.Table("package_notes", table => table.AddColumn<string>("description", maxLength: 255, nullable: true));

public override void Down(Schema schema)
    => schema.Table("package_notes", table => table.DropColumn("description"));
```

`TableBlueprint.AddColumn<T>` must retain EF's type mapping by leaving the provider-specific store type unset. It does not exist yet. The migration also needs
the frozen historical target model described above.

For example, the first migration's generated partial calls a version-specific builder that is never changed after release:

```csharp
protected override void BuildTargetModel(ModelBuilder modelBuilder)
    => PackageNoteModelV1.Build(modelBuilder);
```

The current snapshot represents the latest model separately. A later change must not edit `PackageNoteModelV1` or delegate it to the mutable current model.

```csharp
public OperationBuilder<AddColumnOperation> AddColumn<T>(string name, int? maxLength = null, bool nullable = false)
{
    ArgumentException.ThrowIfNullOrWhiteSpace(name);
    return _builder.AddColumn<T>(name, _name, maxLength: maxLength, nullable: nullable);
}
```

1. Add `ExamplePackageDbContext` under `Laravel.ExamplePackage/`, reusing or replacing the package's existing example entities as appropriate. Integrate or
   replace the review proof in `Laravel.ExamplePackage/PortableProofContext.cs`, `Laravel.ExampleApp/PortableProofContextFactory.cs`, and their tests; do not leave
   a second proof-only context or factory in the shipped example. Follow the file-deletion confirmation rules if removing proof files. Register it through
   the example package's selected provider in `Laravel.ExampleApp/ExampleApplication.cs` after `WithDatabase` and `WithPackageDatabaseConfiguration`. Set the
   stable history table named above. Configure the package model inside its own context, with no dependency on host or other package persistence types. When
   moving `PackageNote` into that context, remove the host's `Widget.PackageNoteId`, its `HasOne<PackageNote>` mapping, package registry selection, and
   host-owned package table and foreign-key operations; update the example migration integration and registry tests with the replacement model and schema.
   Update `Laravel.Tests/ExampleAppTests.cs`: its route test selects `ExamplePackageServiceProvider` without a database today, so configure the host database
   and package callback first while retaining its route assertions. Keep the unselected-provider test free of package registration.
2. Add a package-context design-time factory under `Laravel.ExampleApp/` using the same `ExampleApplication.Configure` path as runtime. Make its returned context
   own the factory-created host and scope and dispose them exactly once; a runtime DI-created context must not own the host. Preserve construction and cleanup
   failures within the factory and multiple failures within context disposal; don't promise to preserve EF's separate operation exception across its `using`.
   Verify EF's design-time factory precedence and creation/disposal behavior using EF 9.0.21 source and native tooling.

   > ⚠ **Performance note:** The proof context's synchronous `Dispose()` blocks on asynchronous scope and host cleanup. A cleanup operation that captures the
   > caller's single-thread synchronization context can deadlock. Native EF tooling requires synchronous disposal, so the synchronous path must still wait, but
   > invoke asynchronous owned-resource cleanup on the thread pool rather than starting it on the blocked context. Keep the asynchronous path directly awaited,
   > retain cleanup ordering and all failure aggregation, and don't offload ordinary runtime context disposal. Add a bounded test using a single-thread
   > synchronization context and an attached disposable that asynchronously yields; assert that synchronous disposal completes and releases each resource
   > once. Ensure the test releases or pumps the controlled context in a `finally` block so a regression cannot leave a blocked worker behind. Also keep the
   > existing synchronous and asynchronous dual-failure tests. The deadlock risk was traced, not reproduced in the audit.

   For the synchronous design-time boundary, the relevant shape is:

   ```csharp
   Task.Run(async () => await DisposeOwnedResourcesAsync().ConfigureAwait(false)).GetAwaiter().GetResult();
   ```

   Call this only when owned asynchronous resources are attached; preserve exceptions from base disposal and both owned resources as described above.
3. Pin no new framework version. Verify licenses for the resolved design/tool tree first; add EF design-time dependency only where needed. Scaffold a create
   migration and a later add-column migration with native EF tooling, then express each once with the existing `Schema` DSL in
   `Laravel.ExamplePackage/Migrations/`, keeping stable EF migration IDs and reversible `Down` methods. Extend the existing table DSL with a provider-neutral
   add-column wrapper that creates native EF operations; don't require package
   authors to use `NativeBuilder` or specify SQLite `TEXT` for this change. Preserve the native escape hatch; update or replace disposable example application
   migrations as useful. Use the package-owned frozen target models and current snapshot described in the contracts above.
4. Test the exact same package-authored migration classes on real SQLite and MySQL, without provider-specific guards that reject either supported provider. Cover
   runtime/design-time parity, package-assembly discovery, no publishing, fresh installation, repeat execution, a populated upgrade from the first migration to the
   second, rollback with retained data, isolated histories, failure/cleanup propagation, and provider-correct identity and types. Include a supported constraint
   change requiring a SQLite table rebuild and verify both directions using the correct historical EF target models. Verify pending-model validation is enabled and
   reports actual drift.
5. Run `dotnet tool restore`; run
   `dotnet ef migrations list --project Laravel.ExamplePackage --startup-project Laravel.ExampleApp --context ExamplePackageDbContext` and the corresponding
   `migrations script` and `database update` commands. Use `database update --connection "Data Source=<disposable path>"` against an isolated SQLite database;
   apply the host migration separately to that same database and inspect the new table and both history tables. Run focused tests, the required build, and the full
   test project suite with real MySQL configured.
6. Update `README.md`, `Laravel/README.md`, `Laravel/AGENTS.md`, `Laravel.ExamplePackage/README.md`, `Laravel.ExampleApp/README.md`, and
   `docs/standards/glossary.md`. State provider registration order, history naming and stability, package ownership, explicit EF commands and separate provider
   behavior, package-owned loading without publishing, design-time factory setup, supported DSL operations and native escape-hatch limitations, no startup
   migration, existing-installation non-adoption, partial-DDL recovery, and no cross-context ordering or atomicity guarantee. Do not create ADRs or link durable
   docs to this plan.

## Verification

Use xUnit v3 in `Laravel.Tests/`, existing SQLite in-memory patterns, and `MySqlTestServer` and `MySqlTestDatabase` with a disposable MySQL 8 server and
`LARAVEL_TEST_MYSQL` configured. Run focused database, registry, and example tests; then run `dotnet build Laravel.sln --no-restore` and
`dotnet test Laravel.Tests/Laravel.Tests.csproj`. Run the native EF commands in Step 5 and inspect the SQLite database. No Qlty baseline smell belongs to this
slice. Do not skip tests or suppress diagnostics.
Do not add a test dependency, scratch runner, or bespoke harness.

## Documentation

Update the six maintained documentation files in Step 6 with all listed ownership, tooling, compatibility, and recovery details. Document the public
design-time resource ownership contract and the accepted native EF disposal boundary. Do not create ADRs or link durable documents to a plan.
Record rationale and ownership in the existing documentation.

## Acceptance Criteria

- The selected package owns its context, two reversible DSL migrations, frozen historical targets, and current snapshot; no migration source is published to
  the host and no startup migration runs.
- The same migration classes pass fresh installation, repeat, populated upgrade, constraint rebuild and rollback, retained-data, identity, type, and drift tests
  on SQLite and MySQL. The host and package histories remain distinct.
- Runtime and design-time provider, database, migration assembly, and history match. Resource ownership, rejection, cleanup, and dual-failure tests pass,
  including the bounded synchronization-context case.
- Native EF list, script, and update commands succeed; the required focused tests, solution build, and full test project pass with MySQL configured.
- The six durable documentation updates ship with the behavior.

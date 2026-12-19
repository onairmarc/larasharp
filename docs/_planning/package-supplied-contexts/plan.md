# Package-supplied migrations — implementation plan

## Goal

Let an explicitly selected package supply versioned migrations written with the existing LaraSharp C# schema DSL. Generate application-owned EF migration
adapters so host and package migrations run through the same application `DbContext`, migrations assembly, snapshot, and EF history table. EF Core owns
discovery, ordering, SQL generation, execution, and history; LaraSharp must not implement a migration engine. Package migration bodies stay in their package.
The desired experience generates commit-ready metadata during a normal build, without rewriting released artifacts. Support SQLite and Pomelo MySQL without
requiring separately authored migration bodies. Installation alone does not select a package, and application startup does not run migrations.

Package authors' LaraSharp migrations are the canonical history of their schema. Do not require them to maintain separate historical EF models. The build must
derive the supported schema history from those migrations and provide EF with its required metadata; this model-generation work must not execute migrations or
replace EF's migration engine. Prove the supported boundary and fail explicitly if an operation cannot supply the metadata EF needs.

## Fragility audit report

**Scope and evidence.** Reviewed the existing DSL adapter, application model registry, example context and factory, EF Core 9.0.21 migration discovery,
scaffolding, migrator, and SQLite rebuild implementation. The shared-context design and build-time generator are not implemented. The proof in
`Laravel.Tests/Database/SharedMigrationProofTests.cs` shows that handwritten adapters forward package operations into one EF context and history, including
SQLite rebuild and rollback and MySQL upgrade and rollback. It does not prove artifact generation, stable released history, or native `dotnet ef`.

- **F1 — an adapter absent from EF discovery never runs (high; confirmed).** EF's `MigrationsAssembly.Migrations` scans one configured assembly and accepts only
  migration classes bearing the exact active context type. A package migration associated with another context or present only in a referenced assembly is not
  discovered, so EF cannot execute or record it. This blocks the requested shared context. Generate application-assembly adapters with that exact context,
  verify each selected package version is represented, and test real EF list, script, update, and downgrade commands.
- **F2 — an incorrect historical model can break or corrupt a SQLite rebuild (high; confirmed).** EF's `Migrator.GenerateDownSql` passes the previous
  migration's target model to the provider. `SqliteMigrationsSqlGenerator.RewriteOperations` recreates the table using that model's columns and constraints.
  A current or incomplete model is not the historical table definition and may omit data or fail SQL generation. This blocks safe rollback of shared
  migrations. Freeze the complete application target model per migration; verify populated, interleaved upgrades and both rollback directions. Never silently
  regenerate released targets from the current model.
- **F3 — migration IDs control application and rollback (high; confirmed).** EF's `Migrator.PopulateMigrations` matches applied IDs against its history and
  sorts the remaining IDs, not package versions or install order. Duplicate IDs fail discovery or mask an already applied operation; adding an older-sorting ID
  after a deployed migration makes target migrations and generated scripts represent a different order from deployment. Reject collisions and non-append-only
  additions before producing artifacts; test package/host collisions and a late-installed package with old package version identifiers.

**Failure handling and simplification.** Fail generation with the package, version, migration ID, and reason before writing partial artifacts when metadata
cannot be represented, identities conflict, or ordering is unsafe. Preserve existing artifacts on failure. EF owns runtime migration errors and DDL; document
partial-DDL recovery without claiming universal rollback. Use EF's existing migrations services and schema operations rather than a second executor, history
table, or runtime schema executor. UI and routing are outside scope. Unsupported native SQL and arbitrary callbacks do not prove a reconstructible EF model; reject
unsupported automatic generation rather than guess. Remediate discovery and identity before snapshot and provider verification.

## Out of scope

- Separate package contexts, histories, migration engines, automatic startup DDL, cross-context orchestration, and automatic discovery of unselected packages.
- Copying package migration bodies into the host, modifying released migrations, automatic adoption of existing tables, and automatic history baselining.
- Automatically inferring complete EF models from arbitrary C# callbacks, native SQL, or provider-specific operations; unknown metadata must fail explicitly.

The existing application and package migrations in this repository are examples, not production migrations. The user explicitly permits replacing, regenerating,
or removing them for this feature, even when committed. Do not preserve their IDs, snapshots, schemas, or compatibility at the expense of a simpler design.
Obtain any file-deletion confirmation required by the active file-operation rules when executing the plan. Once the new example migration sequence exists, test
its version-to-version upgrade and rollback to prove the intended package contract.

## Affected components

| Component | Change | Purpose |
| --- | --- | --- |
| `Laravel/Foundation/ApplicationBuilder.cs` | Modify | Select package model and migration contributions for the application context. |
| `Laravel/Database/` | Modify | Supply the smallest EF-compatible operation bridge and package migration contract. |
| `Laravel.Generators/` and build integration | Modify | Produce deterministic application-owned adapters and safe commit-ready metadata. |
| `Laravel.MigrationTool/` | New | Internal build-time tool that loads the host and uses EF design-time model and code-generation services. |
| `Laravel/Properties/Laravel.targets` and `Laravel/Laravel.csproj` | New / modify | Wire and package the guarded build target and its tool assets. |
| `Laravel.ExamplePackage/` | Modify | Supply versioned DSL migration bodies and the metadata needed for their model states. |
| `Laravel.ExampleApp/` | Modify | Show one host context and the native EF design-time workflow. |
| `Laravel.Tests/` | Modify | Verify the build, EF tooling, unified history, failure paths, and SQLite/MySQL behavior. |
| Existing READMEs, guidance, and glossary | Modify | Document ownership, tooling, compatibility, and recovery. |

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

The repository also requires the full `Laravel.Tests` project suite and `dotnet build Laravel.sln --no-restore`. Run both after each slice.

## Architecture

### Context and migration ownership

The application's `WithDatabase<THostContext>` remains the sole database context registration for this feature. The application declares selected package
providers once in build-readable application-owned metadata. Generated application setup registers those same providers at runtime, so package selection cannot
silently differ between build and runtime. Existing explicit `WithProvider<T>()` remains available for providers outside this shared selection. Package selection
contributes its models and migrations to the application context; it does not register a package context, database callback, migrations assembly, or history
table. Preserve the host's chosen EF provider, connection, migration assembly, history configuration, registries, and design-time factory. The application
migrations assembly contains adapters
associated with the exact host context, while package assemblies retain the handwritten bodies. The selected package migrations and host migrations form one
append-only EF sequence, and EF alone decides what to apply, generates SQL, executes commands, and records history.

The following proposed shape keeps one declaration; these APIs do not exist yet. The integer defines boot order, and duplicate provider types or order values
fail at build time:

```csharp
[assembly: PackageProvider(typeof(ExamplePackageServiceProvider), order: 0)]

var builder = Application.Configure(args)
    .WithDatabase<ExampleDbContext>(configureDatabase, models =>
    {
        models.AddRegistry<Models>();
        GeneratedPackageProviders.AddModels(models);
    })
    .WithGeneratedPackageProviders();
```

`AddModels` and `WithGeneratedPackageProviders` are both generated from the same declaration. Model registries must be contributed inside the existing
`WithDatabase` callback, before `ModelOptions.Freeze()`; runtime providers keep the existing `WithProvider` registration and boot behavior.

`Laravel.Database.Migrations.Migration` already translates DSL callbacks to EF `MigrationOperation` objects. The proof forwards a package migration's
`UpOperations` and `DownOperations` after setting `ActiveProvider`; the implementation must preserve that provider before accessing either cached list. Preserve
`Schema.NativeBuilder` and native application migrations. Provider-specific SQL or annotations remain the author's responsibility and aren't proof that a
portable historical model can be derived.

The adapter body proven in the test uses EF's native operation list; the generated class also needs the host context attribute, stable migration ID, `Down`,
and its frozen application target model:

```csharp
protected override void Up(MigrationBuilder builder)
{
    var packageMigration = new PackageInitial { ActiveProvider = ActiveProvider ?? throw new InvalidOperationException() };
    foreach (var operation in packageMigration.UpOperations)
    {
        builder.Operations.Add(operation);
    }
}
```

### Historical models and build artifacts

The package DSL is the canonical schema history. A build-time metadata projection may reconstruct supported table states from those operations, but it must
not generate SQL, apply or order migrations, maintain a second history, or inspect a live database. EF remains the only migration engine. Reuse EF's model and
design-time code-generation services where they can express the required state. Do not require package authors to hand-maintain historical snapshots.

EF's snapshot is an EF model, not a list of schema operations: its scaffolder compares the current design-time model with the previous snapshot, and SQLite
uses each migration's target model for table rebuilds. The existing DSL also permits arbitrary native SQL and C# callbacks, so do not claim all metadata can be
inferred from syntax. Prove the exact supported operations, including every field needed by a populated rebuild, and fail with an actionable diagnostic before
writing artifacts for operations that cannot be represented. Existing native migrations and `Schema.NativeBuilder` must keep working; don't silently represent
unknown schema effects as if they were known.

The proof shows that provider annotations need translation into EF model semantics: SQLite's `Sqlite:Autoincrement` operation needs a value-generated-on-add
property in the projected model. Compare projected relational models with EF's models on both providers; copying annotations alone is not enough. A production
projector must cover every advertised DSL operation, preserve keys, indexes, defaults, constraints, and provider metadata, and reject anything it cannot
represent. Cover existing `Schema.Create`, `Drop`, `Rename`, and `Table` operations; the `Blueprint` column, identity, timestamp, nullable, unique, and
annotation operations; and the existing `TableBlueprint` column, index, primary-key, unique-constraint, and foreign-key operations. Add a provider-neutral
add-column operation for the example. Support native EF operations only when their effects are represented faithfully; reject opaque schema-changing SQL.
Don't use EF internal APIs that require suppressing analyzer diagnostics.

Each application-owned adapter needs a stable, unique, append-only EF ID and a complete frozen target model for the entire application at that point. The
application snapshot reflects the latest model. A normal build must preserve existing committed historical artifacts byte-for-byte, produce deterministic new
artifacts, serialize concurrent writers, and leave committed artifacts unchanged on handled generation errors. A package version supplied after host migrations
must append to the application sequence, not inherit a timestamp that sorts before already released migrations. Package removal or upgrades must not invalidate existing
adapters or break rollback. The shared provider declaration is the build-time and runtime source of package selection.

Generate application migration artifacts under `Laravel.ExampleApp/Migrations/PackageGenerated/` for the example and include them in the application assembly;
keep the single EF snapshot in the application's migration set. The proposed normal-build flow first compiles the host with committed artifacts, runs the
metadata generator against that compiled host and its design-time services without triggering another EF build, then, only if artifacts changed, invokes one
guarded compile with generation disabled. The outer build returns the final assembly, not the bootstrap assembly. Reject recursive reentry and validate this
two-pass flow on clean, incremental, concurrent, and native EF tooling builds before treating it as supported. Stage outputs before publishing and detect an
interrupted publication on the next build. A failed or interrupted build must not report success or allow EF tooling to use an incomplete generation. Test
recovery without overwriting existing committed historical artifacts.

Implement the post-compile work in the internal `Laravel.MigrationTool/` .NET tool and invoke it from `Laravel/Properties/Laravel.targets`; package the target
and tool assets through `Laravel/Laravel.csproj` as build assets. This tool creates metadata and adapters only; it is not a user-facing migration command and
must not execute migrations or persist migration history. The existing `Laravel.Generators` analyzer generates the shared selection and registration from the
application compilation. Verify project-reference and packed-package consumption, dependency loading, and license compliance for the tool's full resolved tree.

For first-time allocation, sort newly selected package migrations by declared provider order and package version order. Starting after the latest committed EF
timestamp, assign each an ID with the next valid `yyyyMMddHHmmss` second and a collision-checked package-qualified name. Persist the package identity, version,
assigned ID, and a deterministic representation of its supported `Up` and `Down` operations for each provider in the generated application artifact. Reuse the
ID on every later build; compare the released operation representations before writing and reject overflow, conflicts, missing or changed released inputs,
and non-append-only host migrations with an actionable diagnostic. EF continues to sort and execute the IDs. An application must retain a package version
that contains every referenced migration body, even after disabling the provider; reject removal while generated adapters still reference it.

**Proof boundary.** `Laravel.Tests/Database/SharedMigrationProofTests.cs` manually forwards package operations and projects the example's create-table,
add-column, and add-check operations into historical target models. EF's relational model differ finds no differences from the reference models for the two
tested versions with SQLite and MySQL provider configuration. Populated SQLite and MySQL upgrades and rollbacks pass with host and package migrations
interleaved in one EF history; the SQLite case performs table rebuilds. The proof also creates a fresh previous migration target model and applies an interleaved
host change and package operations through EF's mutable metadata API, matching the reference relational model on both providers. It reconstructs those models at
runtime only for the test; production must instead freeze generated historical metadata. It does not prove committed build artifacts, stable history, arbitrary
host-model composition, or native EF commands. The separate-context proof is not evidence for the new architecture.

## Implementation steps

### Slice 1 — prove generation for one shared-context migration sequence

Observable result: a normal example-app build produces commit-ready adapters and EF metadata from a package's LaraSharp migrations, and `dotnet ef` applies
them through the existing application context and history. This slice is a feasibility gate: if it cannot meet the metadata and immutability requirements,
stop and report the exact counterexample rather than shipping guessed models or creating a migration engine.

1. Check the branch and main branch, read the applicable guidance and policies, and trace the existing generator, model selection, context factory, migration
   adapter, and EF 9.0.21 design-time paths. Preserve unrelated working-tree changes. Add module guidance and a README for `Laravel.MigrationTool/`, and link
   them from the root README.
2. Implement the single-provider declaration and generated runtime registration for the example, then extend
   `Laravel.Tests/Database/SharedMigrationProofTests.cs` and the existing example projects to demonstrate a host migration, a package create migration,
   a host migration, and a package alter migration. Derive package schema states from the handwritten DSL operations, not handwritten historical models.
   Include keys, indexes, identity, nullability, lengths, and a constraint change that requires a populated SQLite table rebuild.
3. For each new adapter, instantiate the immediately preceding application migration and obtain its fresh, uninitialized `TargetModel`. Project the package
   operations into its `IMutableModel` before EF finalizes it, following the bounded proof. For an initial migration, start with an empty model. Use EF's
   `IMigrationsCodeGenerator.GenerateMetadata` and `GenerateSnapshot` to emit a frozen application target model and the current snapshot; never retain runtime
   replay of old migrations.
   Compare generated models against EF's relational models, including the current context model. Reject unsupported schema operations, a non-mutable previous
   target model, and unknown metadata rather than omit them. Prove composition with real native EF-generated host migrations, not only the proof's model.
4. Generate application-context adapter classes that forward each package migration's operations with the active provider, retaining EF migration IDs and
   context attributes. Confirm native `dotnet ef migrations list`, `migrations script`, and `database update` discover and execute the generated adapters.
   Verify each host and package migration appears exactly once in the host's history, no second history is created, and startup performs no DDL.
5. Exercise fresh install, repeat application, populated upgrade, targeted downgrade across both host and package migrations, and reapplication using real
   SQLite and MySQL. Test identity, types, constraints, data retention, model drift, failure propagation, and partial-DDL recovery.
6. Test clean and incremental builds, identical repeat output, concurrent builds, interrupted generation and recovery, a package first
   installed at its latest version, and an upgrade after a later host migration. Verify released artifacts remain byte-identical and only newly appended IDs are
   allocated. Missing, changed, duplicate, or unsupported inputs fail before changing committed output.
7. Run focused tests, `dotnet build Laravel.sln --no-restore`, and `dotnet test Laravel.Tests/Laravel.Tests.csproj` using the existing disposable MySQL fixture.
   Do not skip tests, suppress EF pending-model warnings, or use a scratch project.

### Slice 2 — make package migration selection and upgrades reliable

Observable result: a host selects a package, builds its artifacts, and uses ordinary EF tooling for host and package changes without copying package migration
bodies or maintaining a second database history.

1. Turn the proved mechanism into the smallest public package migration contract and build integration. Generate runtime provider registration from the same
   build-readable application declaration used for migrations. Cover multiple packages, unselected packages, duplicate selection, a
   missing package version, and package removal without silently losing released migrations.
2. Give each package migration a durable package identity and version. Allocate and persist a distinct application EF ID in append order; never use an old
   package timestamp to insert a migration before existing application history. Validate all IDs, package identities, version sequences, and artifacts before
   writing. A package upgrade that changes or removes an already referenced migration fails clearly; a package removal cannot leave missing executable history.
3. Preserve native host EF migration generation, historical metadata, configured migrations assembly, and the design-time factory. Verify native EF-generated
   host migrations can be interleaved with generated package adapters. Include `dotnet ef migrations add`, list, script, update, and downgrade in the example
   application and compare runtime and design-time models. The build must not mutate released artifacts when EF invokes a nested design-time build.
4. Keep the same package DSL migration classes on SQLite and MySQL, including reversible upgrade and rollback. Extend the DSL only where the example needs a
   provider-neutral operation; keep `Schema.NativeBuilder` and document the unsupported automatic-projection boundary. Check the full resolved license tree
   before adding dependencies.
5. Update `README.md`, `Laravel/README.md`, `Laravel/AGENTS.md`, `Laravel.Generators/README.md`, `Laravel.ExamplePackage/README.md`,
   `Laravel.ExampleApp/README.md`, and `docs/standards/glossary.md`. Explain package selection, generated committed artifacts, stable IDs, native EF commands,
   package upgrade and removal, supported DSL and native escape hatch, no startup DDL, existing-installation non-adoption, and partial-DDL recovery.
6. Run focused tests, the required solution build, and the full test project suite. Include real provider tests and preserve cleanup errors.

### Final engineering gates

1. After all behavioral slices and tests pass, load `change-audit` with the `skill` tool; account for every changed branch file, implement accepted data-structure,
   state-representation, and control-flow simplifications, and rerun focused tests plus the required build and full test suite.
2. For the final fragility-audit verification, load `fragility-verify-changes` with the `skill` tool after `change-audit`; verify F1, F2, F3, all changed paths, cleanup,
   and failure behavior. Remediate each
   eligible proved finding in this same verification step, add focused tests, and repeat until clean; do not create another plan. Run `qlty smells --all` from the
   repository root, compare against the baseline, and fix new smells in changed code.
3. Only after every sub-plan succeeds, the agent running `plan-execute` deletes the `docs/_planning/package-supplied-contexts/` plan directory and updates `docs/_planning/_index.md`
   in the same change, following the repository planning lifecycle and file-deletion approval rules.

## Configuration

No package-specific history table or provider callback. The application has one build-readable provider selection declaration shared with generated runtime
registration. A private MSBuild reentry guard must disable generation in the single guarded compile; it is not a public application configuration setting.

## Migration

The example package supplies reversible create and alter DSL migrations. Their generated application adapters and host migrations use the application's one EF
history table. No production backfill or automatic adoption is included. Existing repository example migrations and snapshots may be replaced.

## Tests

Use xUnit v3 in `Laravel.Tests/`; the exact project command is `dotnet test Laravel.Tests/Laravel.Tests.csproj`. Run focused database tests and then that full
project command for each slice, plus `dotnet build Laravel.sln --no-restore`. Use existing SQLite in-memory connection patterns, host-backed registration tests,
and isolated real MySQL database patterns. No scratch runner, bespoke harness, skipped tests, or new test dependency.

Cover each success and error scenario named in the steps, including unified history, append-only IDs, immutable artifacts, design-time parity, pending-model
validation, populated rebuilds, reverse migration, and no automatic DDL. Run real native EF commands. Qlty baseline from `qlty smells --all`: complexity 18 in
`Laravel.Generators/ModelRegistryGenerator.cs:Emit`. If this method is changed, assign its smell to that slice and run the affected-path scan; otherwise leave it
untouched. Final verification runs `qlty smells --all` and adds no changed-code smells.

## Documentation updates

Update the maintained documentation files listed in Slice 2. Record rationale and ownership in those existing docs, not an ADR. Synchronize
`docs/_planning/_index.md` with this active plan and remove its entry when execution completes.

## Plan validation

**Status:** Validated by plan-review; workflow lenses and planning review are complete.

The build-time artifact flow is a proposed design, not a completed proof. Slice 1 is a hard feasibility gate: stop if the required generated models, native EF
tooling, immutable history, or two-pass build cannot be demonstrated without a migration engine.

## Plan lifecycle

This plan is throwaway scaffolding, not durable documentation. Once every sub-plan succeeds and its durable docs land, the agent running `plan-execute` deletes
the entire `docs/_planning/package-supplied-contexts/` directory (this `plan.md` and any split sub-plans) in the same change. Preserve all plan artifacts until
then; do not delete, move, rename, stage for deletion, or restore them. A missing or staged-deleted plan directory at commit time is intentional and must not be
restored. `docs/_planning/README.md` and file-deletion approval rules govern.

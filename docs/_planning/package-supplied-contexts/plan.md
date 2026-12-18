# Package-supplied contexts — implementation plan

## Goal

Let an explicitly selected LaraSharp package register its own EF Core context against the host's configured database. Package authors write one versioned
migration sequence using the existing `Laravel.Database` DSL and ship it with their context. The same authored migrations must execute predictably on SQLite and
Pomelo MySQL through native EF operations; package authors do not write separate migration sequences for each provider. EF loads those migrations from the
package assembly when a host developer explicitly runs `dotnet ef`; it does not copy migration source into the host. Runtime and design-time contexts must use
the same provider, database, migration assembly, and isolated history. Installing a package alone does not select it, and host startup does not automatically
execute migrations.

## Fragility audit report

**Scope and evidence.** Reviewed `Application.Configure`, `ApplicationOptions`, `ApplicationBuilder.WithDatabase`, `WithProvider`, `BuildAsync`,
`ModelRegistryExtension`, the example's EF design-time factory and context disposal, package provider and models, EF 9.0.21 migration discovery,
`DbContextOperations` and `Migrator`, existing SQLite/MySQL migration tests, and native EF relational options. The registration design is not implemented;
the later proof tests cover only the explicitly listed example paths. Two acceptance-blocking failure chains are validated.

- **F1 — package context cannot use the existing registration path (high; confirmed).** `WithProvider<T>` calls a package's `Register` method.
  `ApplicationBuilder.WithDatabase<TContext>` rejects a second context whenever `_databaseRegistered` is set. Calling it for a package after the host's
  `WithDatabase` therefore throws and poisons provider registration; package registration through this API cannot coexist with the host. Native DI can register
  other contexts independently, but doesn't provide the planned package configuration and history contract. Add the distinct `WithPackageDatabase<TContext>`
  registration below without weakening `WithDatabase`'s existing single-host-context contract. Test the existing rejection and successful host-plus-package
  registration, duplicate package context, missing host database, and both provider selection orders specified below. Evidence:
  `Laravel/Foundation/ApplicationBuilder.cs:27-37,84-144`; existing provider failure tests are in `Laravel.Tests/Foundation/ServiceProviderTests.cs`.
- **F2 — shared EF history can hide an independent migration (high; confirmed).** EF 9.0.21 `Migrator.PopulateMigrations` compares migration IDs against all IDs
  returned by the configured history repository. Two contexts sharing a history table and the same ID cause the second context's migration to be treated as
  applied, even though its operation never ran. Use stable, explicitly named, distinct package history tables, verify them against the host and other selected
  package histories before exposing a context, and test two contexts with the same migration ID and different tables. Do not infer adoption from an existing
  history table. Evidence: EF Core 9.0.21 [`Migrator.PopulateMigrations`](https://github.com/dotnet/efcore/blob/v9.0.21/src/EFCore.Relational/Migrations/Internal/Migrator.cs).

**Target failure handling.** Reject a missing host database or callback, duplicate context or history identity, invalid history name, non-relational or multiple
providers, and conflicting package registration with clear exceptions before package DDL. An unsupported migration provider fails before package schema
operations, although EF may already have created the history table. Errors raised during package provider registration propagate through the existing
`WithProvider` failure boundary and poison that builder. EF invokes the database options callback lazily during context resolution; its exceptions propagate at
resolution, not through that earlier provider-registration boundary. Runtime provider and EF errors propagate without translation, except that native EF tooling
can mask an operation failure if context disposal also fails, as explained below. The existing host/factory owns scope and host disposal; preserve construction
and cleanup failures within the factory and all failures within context disposal. Do not add a second logging boundary. EF owns
transaction, connection, DDL, and history behavior. Do not claim transactional rollback for all providers.

**Native EF disposal boundary.** EF Core 9.0.21 `MigrationsOperations.UpdateDatabase` runs `migrator.Migrate` inside `using (var context = ...)`, and
`ScriptMigration` also uses `using var context`. If the EF operation throws and the context's `Dispose` then throws, C# propagates the disposal exception
instead of the operation exception. The context cannot inspect the exception already unwinding in EF's caller. The requested preservation of both failures
therefore conflicts with unmodified native EF tooling. The user chose native tooling and accepts that boundary. The factory preserves its own construction and
cleanup failures, and the context preserves failures raised by its own base, scope, and host disposal.

**Simplification and coverage.** Reuse the existing DSL's EF operations, an explicit host-supplied provider-and-connection callback, and native EF context
registration, migration assembly discovery, history repository, and tooling. No assembly scanner, context coordinator, custom migration engine, dependency
graph, automatic execution, startup DDL, CLI, or custom persistence table beyond EF's separate history is needed. No new retry, lock, or cross-context
transaction is justified. Explicit skips: web routing and UI are outside the change; speculative network failures without a reached failure chain are not
findings. EF documentation and EF Core 9.0.21 source establish that the selected migrations assembly defaults to the context assembly and migrations are
filtered by context type and migration ID.

**Remediation order.** Resolve F1 in the registration slice; resolve F2 in the same slice before running any migrations. Prove package-owned EF tooling and
disposal in the next slice. For every new failure path, add the focused regression test in its owning slice.

## Out of scope

- Automatically discovering installed packages, adding a package migration scanner, startup DDL, a Spectre CLI, migration orchestration, rollback across contexts,
  and a dependency graph. Host developers select package providers and explicitly run EF commands per context.
- Publishing or copying package migration source into the host, tracking published copies, and switching an existing database between published and package-loaded
  migration ownership. Leave these for a separately designed feature; do not add publication APIs, modes, or speculative extension points.
- Automatically adopting host-owned package tables or baselining package history. A real existing installation needs a separately reviewed transition; no
  transition is required for this repository's disposable examples.
- Combining host and package migrations into one EF context or history; arbitrary cross-context schema customization; separately authored migrations per provider;
  and silently changing a deployed history table.

The existing application and package migrations in this repository are examples, not production migrations. The user explicitly permits replacing, regenerating,
or removing them for this feature, even when committed. Do not preserve their IDs, snapshots, schemas, or compatibility at the expense of a simpler design.
Obtain any file-deletion confirmation required by the active file-operation rules when executing the plan. Once the new example migration sequence exists, test
its version-to-version upgrade and rollback to prove the intended package contract.

## Affected components

| Component | Change | Purpose |
| --- | --- | --- |
| `Laravel/Foundation/ApplicationBuilder.cs` | Modify | Register package contexts alongside the single host context while reusing host database setup. |
| `Laravel/Database/Internal/` | Modify or add | Apply package-specific EF migration assembly and isolated history without changing the host context. |
| `Laravel.ExamplePackage/` | Modify | Demonstrate a package-owned context, provider registration, and one cross-provider DSL migration sequence. |
| `Laravel.ExampleApp/` | Modify | Demonstrate native EF design-time creation of the selected package context using the host configuration. |
| `Laravel.Tests/` | Modify | Verify registration, isolation, EF tooling, failure paths, and real SQLite/MySQL behavior. |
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

### Registration and database ownership

Add `ApplicationBuilder.WithPackageDatabaseConfiguration(Action<DbContextOptionsBuilder> configure)` and
`ApplicationBuilder.WithPackageDatabase<TContext>(string historyTable)` for a `DbContext`. The host calls `WithDatabase<THostContext>`, supplies a reusable
provider-and-connection callback, then selects package providers. A selected package provider calls `WithPackageDatabase` during `Register`. Reject a missing
host database or package database callback immediately with a message naming the missing operation. Both methods return the same builder. Reject a null
callback, a second package database configuration, and calls after build begins before changing builder or service state.

Do not replay the complete host `WithDatabase` callback: it may contain a host-only compiled model, seeder, or interceptor. The explicitly supplied package
database callback configures the same provider and connection as the host, without host-only settings. The host owns keeping these configurations aligned; show
reuse of one provider-and-connection callback in the example. Register package contexts with native `AddDbContext<TContext>` and invoke the package callback for
each package's options. Preserve the host's `WithDatabase` behavior, registry selection, model cache key, and exception behavior. Package contexts use their own
`OnModelCreating` and do not inherit the host's model registries. The package callback must configure exactly one relational provider. Preserve connection and
provider options while overriding the package's migrations assembly to `typeof(TContext).Assembly` and its history table to the supplied stable name. Use EF 9's
`RelationalOptionsExtension` clone methods and `IDbContextOptionsBuilderInfrastructure.AddOrUpdateExtension`; preserve the provider extension's runtime type.
Clear the callback's string migrations assembly, set history name and schema, and set the package assembly object **last**: EF gives the string precedence, and
its EF 9 relational options copy constructor does not copy the assembly object on subsequent clones. The explicitly named history table uses the provider's
default schema. Never transfer a callback's migrations assembly or history name into a package. Package migrations derive from
`Laravel.Database.Migrations.Migration` and use `Schema`, `Blueprint`, and `TableBlueprint`. The framework translates supported DSL operations into native EF
operations for the active provider; `Id()` already selects its SQLite or MySQL annotation this way. Preserve `Schema.NativeBuilder` and native EF application
migrations. A native escape hatch remains supported, but provider-specific SQL or annotations are the author's responsibility and do not themselves establish
cross-provider portability. EF may create its history table before evaluating migration operations; do not claim otherwise.

Validate a nonblank history table containing only ASCII letters, digits, and underscores, with at most 48 characters, leaving room under MySQL's 64-character
identifier limit; names must be unique under `OrdinalIgnoreCase`. Reserve the default `__EFMigrationsHistory` and compare with a configured host history name
after host options are materialized. Reject registration of the host context as a package, the same package context twice, an existing DI registration for the
same context or its options, or a history name conflicting with the host. Do not mutate the service collection on a rejected registration. Freeze package
registration when `BuildAsync` begins, and preserve independent state per `ApplicationBuilder`.

The explicit history name is an EF table identifier, not a connection string or a migration ID. Package authors must keep it stable across releases. Changing it
requires an explicit history migration outside this feature. Package providers may register unrelated services and routes as before.

### EF tooling and package-owned artifacts

`Laravel.ExamplePackage` owns a new `ExamplePackageDbContext` and package entities. The implementer may reuse or replace `PackageNote`, the host example model,
and their example migrations rather than introducing a second entity solely to preserve example history. Register the package context through an explicitly
selected package provider with history table `__EFMigrationsHistory_ExamplePackage`. Update the example host, package provider, and affected tests together to
demonstrate the selected design; don't retain a separate provider solely for compatibility with disposable examples.

Create one reversible package-authored DSL migration sequence in the example package and use the repository-local `dotnet-ef` 9.0.21 tool. Replace or regenerate
existing example migrations when useful. Add a package-specific `IDesignTimeDbContextFactory<ExamplePackageDbContext>` in `Laravel.ExampleApp` that reuses
`ExampleApplication.Configure`, resolves the package context's options from the built host, and transfers host/scope ownership to the returned context. Give the
package context a public, explicit design-time resource-attachment method; do not grant the example app access to package internals. Reject null resources,
repeated attachment, and attachment after disposal without taking ownership of the rejected resources. Runtime DI-created contexts never receive attached resources.
Dispose both when EF disposes the context, including construction-failure cleanup; preserve all errors within those boundaries.
Native EF may mask a migration failure when disposal also fails. Use the existing example factory as the starting point. Document that hosts need an equivalent
design-time factory or another native EF-supported design-time setup; no
automatic tooling discovery is promised.

The package's context assembly is the sole migration source in this feature; the host does not receive copied migration files or generate a second migration set
for that package context. Keep package migration IDs and history names stable across releases. Don't add a public contract declaring publication permanently
unsupported; a future publication feature must explicitly reconcile existing IDs, history, and ownership before switching a deployed database.

The package's context assembly contains its one authored migration sequence. Add EF design-time dependency only to the project that needs it and verify the full
resolved license tree before adding any package. EF's provider generates SQL from the same operations. Support SQLite and Pomelo MySQL with the same authored
migration classes and stable IDs, including upgrades and reversals. Native EF discovery and history remain the owners of execution.

**Historical models and snapshot.** Use one package-owned, versioned migration sequence and one package-owned snapshot. For the supported example model, review
the EF-scaffolded metadata and maintain a frozen target model for each migration plus a separate current snapshot. Omit provider-specific store types from that
metadata; include the MySQL identity annotation shown by the proof for generated identities. The user accepted the need to maintain this metadata alongside
scaffolding. Each released historical model must remain unchanged when the current model or a later migration changes. Do not call the live context's model
builder from historical models or regenerate old targets from the current model. Update the snapshot for each new version, test the same authored migration
classes on both providers, and reject model drift. Do not claim this example proves every EF model feature is portable.

Do not put the snapshot in the host or generate it at host build time. EF's default migration assembly discovers migrations and snapshot in the same selected
assembly; a current host model cannot reconstruct historical SQLite rebuild targets. No custom migration service or pending-model warning suppression is needed.
Keep migration IDs and history stable after release.

Review evidence: EF 9.0.21 `MigrationsAssembly` discovers both migration classes and the snapshot in the one selected assembly; it doesn't merge a host
snapshot with package migrations. `Migrator.GenerateUpSql` uses the current migration's target model, while `GenerateDownSql` uses the previous migration's
target model. SQLite's migration SQL generator uses that model to rebuild tables. The existing `ExampleDbContextModelSnapshot` and migration designer files
contain SQLite `INTEGER` and `TEXT` types; the existing MySQL test has a separate migration and no snapshot, so it doesn't prove the shared-model design.
The user authorized a narrowly scoped, repository-native implementation and real-provider test during plan review. For this review proof only, the user
explicitly authorized working in place on `main`
after the branch-creation command was denied; the implementation delivery constraints below remain unchanged.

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

## Implementation steps

### Slice 1 — selected package contexts share the host database safely

Observable result: selecting a provider registers its context alongside the host, while separate histories prevent two same-ID EF migrations from masking each
other.

The intended public call shape, using a shared provider callback, is:

```csharp
Action<DbContextOptionsBuilder> configureDatabase = options => options.UseSqlite(connectionString);
var builder = Application.Configure(args)
    .WithDatabase<ExampleDbContext>(configureDatabase, models => models.AddRegistry<Models>())
    .WithPackageDatabaseConfiguration(configureDatabase)
    .WithProvider<ExamplePackageServiceProvider>();

// In ExamplePackageServiceProvider.Register:
builder.WithPackageDatabase<ExamplePackageDbContext>("__EFMigrationsHistory_ExamplePackage");
```

The two `WithPackageDatabase...` methods are proposed; they do not exist yet. The package provider owns the fixed history name, and the host selects that provider
after its database setup.

1. Check the current branch and main branch as required by delivery constraints. Read `Laravel/AGENTS.md`, repository policies, EF 9.0.21 relational options and DI
   implementation, and all callers of `WithDatabase`, `WithProvider`, and `BuildAsync`.
2. In `Laravel/Foundation/ApplicationBuilder.cs`, retain the host context type, explicit package database callback, and a typed resolver for the registered host's
   `DbContextOptions<THostContext>`; add `WithPackageDatabaseConfiguration(Action<DbContextOptionsBuilder>)` and
   `WithPackageDatabase<TContext>(string historyTable)` with the validation, lifetime, ordering, duplicate, and failure contracts in Architecture. Keep
   `WithDatabase` single-host semantics, existing registry behavior, and existing public API. Package registration must use native scoped EF DI.

   > ⚠ **Performance note:** `ModelRegistryCacheKeyFactory.Create` in `Laravel/Database/Internal/ModelRegistryExtension.cs` joins the already-frozen registry
   > names each time EF requests a model cache key. This occurs during model acquisition, not per query, and its impact is unmeasured. Compute the same identity
   > once after `ModelOptions.Freeze()` in `ApplicationBuilder.WithDatabase`, pass it to `ModelRegistryExtension`, and reuse it in the cache-key factory. Keep
   > calling the inner factory for every key and retain the empty-identity fallback and design-time dimension. Extend
   > `Laravel.Tests/ModelRegistryIntegrationTests.cs` to verify distinct registry sets, repeated contexts, and custom inner keys still produce the same
   > isolation behavior.

   Proposed changed portions, preserving the existing extension's other arguments:

   ```csharp
   var registries = modelOptions.Freeze();
   var registryIdentity = string.Join("|", registries.Select(type => type.AssemblyQualifiedName));
   // Pass registryIdentity when constructing each ModelRegistryExtension.

   // In ModelRegistryCacheKeyFactory.Create:
   var extension = context.GetService<IDbContextOptions>().FindExtension<ModelRegistryExtension>();
   return (inner.Factory.Create(context, designTime), extension?.RegistryIdentity ?? "");
   ```
3. In `Laravel/Database/Internal/PackageDatabaseOptions.cs`, apply the explicit package database callback to package options, validate one relational provider,
   clone that provider's relational extension with package context assembly, stable history name, and no history schema, and add it back via EF's options
   infrastructure. Clear the migrations assembly string and apply both history changes before setting the package assembly object last. Never mutate or reuse the
   host's options object. Test that the final concrete extension retains its package assembly after all changes and that no duplicate provider is added. Use the
   `AddDbContext` service-provider-aware options callback to resolve the existing host options and compare the materialized host history name before package DDL.
   Reject a missing or conflicting history without opening the database. Don't construct a second host context or invoke its callback separately. After the
   package callback, configure `RelationalEventId.PendingModelChangesWarning` to throw so Pomelo doesn't silently bypass the required drift check. Cover this
   behavior for both supported providers without changing host options.
4. In `Laravel.Tests/Database/PackageDatabaseRegistrationTests.cs`, use existing xUnit and host patterns to prove F1 and F2: select two distinct package contexts,
   preserve registration order and provider configuration, resolve each in a scope, and assert host/package model and options isolation. Configure two package
   contexts with the same EF migration ID but different table operations; apply both explicitly and assert each table and independent history. Test duplicates,
   blank/invalid/overlong names, host-history collision, missing host setup, provider-before-host, non-relational and multiple providers, null and duplicate
   package configuration, calls after build, callback errors, existing DI registrations, and no mutation after failed registration validation. Assert that options
   callback errors surface at context resolution and package DDL has not run.
5. Add real-provider tests for SQLite and MySQL. Reuse `Laravel.Tests/TestSupport/MySqlTestDatabase.cs`, which the proof extracted from
   `MySqlMigrationIntegrationTests.cs`. For MySQL use a unique database,
   verify the shared connection target and distinct EF histories, release connections, drop only the allocated database, and preserve both operation and cleanup
   exceptions. `LARAVEL_TEST_MYSQL` is required; missing or unreachable service fails, not skips.
6. Run focused database tests, `dotnet build Laravel.sln --no-restore`, and `dotnet test Laravel.Tests/Laravel.Tests.csproj` with a disposable MySQL 8 service and
   `LARAVEL_TEST_MYSQL` configured. Restore with `dotnet restore Laravel.sln` when needed. Fix failures without suppressions.

### Slice 2 — package authors ship EF migrations and hosts run them explicitly

Observable result: the example host resolves the selected package context and `dotnet ef` applies the package-owned migration independently of the host.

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
   migrations as useful. Use the package-owned frozen target models and current snapshot described in Architecture.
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

### Final engineering gates

1. After all behavioral slices and tests pass, load `change-audit` with the `skill` tool; account for every changed branch file, implement accepted data-structure,
   state-representation, and control-flow simplifications, and rerun focused tests plus the required build and full test suite.
2. For the final fragility-audit verification, load `fragility-verify-changes` with the `skill` tool after `change-audit`; verify F1, F2, all changed paths, cleanup,
   and failure behavior. Remediate each
   eligible proved finding in this same verification step, add focused tests, and repeat until clean; do not create another plan. Run `qlty smells --all` from the
   repository root, compare against the baseline, and fix new smells in changed code.
3. Only after every sub-plan succeeds, the agent running `plan-execute` deletes the `docs/_planning/package-supplied-contexts/` plan directory and updates `docs/_planning/_index.md`
   in the same change, following the repository planning lifecycle and file-deletion approval rules.

## Configuration

No new environment variables, configuration keys, or CLI flags. `historyTable` is a required package registration argument, not a host configuration setting;
the history name is fixed by the package and must not change between releases. The host explicitly supplies the shared provider-and-connection callback,
separate from host-only EF settings.

## Migration

The example package creates its example table and adds a nullable column through two reversible, package-authored DSL migrations and a separate
`__EFMigrationsHistory_ExamplePackage` table managed by EF. No production backfill or automatic adoption is included. Existing repository example migrations and
snapshots may be replaced. Host developers explicitly choose when to run each context's migrations.

## Tests

Use xUnit v3 in `Laravel.Tests/`; the exact project command is `dotnet test Laravel.Tests/Laravel.Tests.csproj`. Run focused database tests and then that full
project command for each slice, plus `dotnet build Laravel.sln --no-restore`. Use existing SQLite in-memory connection patterns, host-backed registration tests,
and isolated real MySQL database patterns. No scratch runner, bespoke harness, skipped tests, or new test dependency.

Cover each success and error scenario named in the steps, including same-ID independent histories, model and options isolation, design-time parity, disposal and
dual-failure preservation, pending-model validation, repeated application, reverse migration, and no automatic DDL. Run real native EF commands. Qlty baseline
from `qlty smells --all`: complexity 18 in `Laravel.Generators/ModelRegistryGenerator.cs:Emit`; it is outside planned affected code. No baseline smell is
assigned. Final verification runs `qlty smells --all` and adds no changed-code smells.

## Documentation updates

Update the six maintained documentation files listed in Slice 2. Record rationale and ownership in those existing docs, not an ADR. Synchronize
`docs/_planning/_index.md` with this active plan and remove its entry when execution completes.

## Plan validation

**Status:** Validated by plan-review; workflow lenses and planning review are complete.

## Plan lifecycle

This plan is throwaway scaffolding, not durable documentation. Once every sub-plan succeeds and its durable docs land, the agent running `plan-execute` deletes
the entire `docs/_planning/package-supplied-contexts/` directory (this `plan.md` and any split sub-plans) in the same change. Preserve all plan artifacts until
then; do not delete, move, rename, stage for deletion, or restore them. A missing or staged-deleted plan directory at commit time is intentional and must not be
restored. `docs/_planning/README.md` and file-deletion approval rules govern.

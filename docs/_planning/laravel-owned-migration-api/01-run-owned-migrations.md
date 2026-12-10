# Run Laravel-owned migrations

## Dependencies

**Blocked by:** none

**Blocks:** 02-support-schema-operations.md, 07-audit-changes.md

## Context

Run an application migration through a Laravel service provider, coordinator, and FluentMigrator 8.0.1, with native numeric history and durable identity
reservations. The example applies and rolls back against SQLite. F1: `MigrationCoordinator.RollbackAsync` reaches native `MigrationRunner.Rollback`, which
intersects applied versions with discovered versions and can revert an older migration when a newer applied migration is missing. Guard both rollback APIs under the
existing lease. Keep the native runner and coordinator rather than creating a second execution or synchronization owner.

Follow repository C# naming and strong typing, native hosting and DI, structured static logging without secrets, scoped disposal, and thread-safety rules. Use xUnit v3
in `Laravel.Tests/`; move file-level helpers from changed test files into cohesive named `Laravel.Tests/TestSupport/` types. Do not run a formatter, suppress
diagnostics, skip tests, or create ADRs. Amend the schema policy as authorized below.

Separate logical statement groups with blank lines, including test setup, actions, and assertions, while keeping related statements together.
Current partial work: the schema policy is amended; `Migration.cs`, `MigrationOperations.cs`, `MigrationVersionAttribute.cs`, `IMigrationProvider.cs`,
`MigrationPackageRegistration.cs`, and `MigrationServiceCollectionExtensions.cs` exist but are not wired into `WithDatabase` or the coordinator. Verify and
complete these types against the contracts below; `MigrationOptions`, `SqliteMigrationProvider`, the bridge, loader, and reservation implementation are absent.

## Owned master-plan scope

Implementation steps Slice 1, steps 1–7; identity and discovery contracts in Architecture; F1 remediation; applicable Tests, Configuration, Migration, and
Documentation updates. Published-origin behavior remains owned by the publication slice.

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

`ApplicationBuilder.WithProvider<T>()` invokes `Register` immediately; host build invokes `Boot` in selection order before route mapping. All application and package
migration registration, assembly selection, and migration provider configuration occur in selected providers' `Register`, not the entry point or `Boot`. Actual
execution stays in the coordinator, command, or opted-in startup. Preserve provider failure, poisoned-builder, boot-order, and cleanup contracts.

Add abstract `Laravel.Database.Migration` with `Up(MigrationOperations operations)` and `Down(MigrationOperations operations)` and
`MigrationVersionAttribute(long version, string migrationId)` with Laravel-owned description, transaction behavior, and breaking-change metadata. Migration
declarations and configuration must not expose FluentMigrator types. Add `MigrationOptions.ScanAssemblyContaining<TMigration>()`,
`AddMigration<TMigration>()`, `UseProvider(IMigrationProvider provider, string connectionString)`, and `EnableAutomaticDiscovery()`. The latter always throws
descriptive `NotImplementedException`, even with a provider; no discovery mechanism is registered. Define
`MigrationPackageRegistration(string PackageId, IReadOnlyList<Type> MigrationTypes)` and `IMigrationDiscoveryProvider.Discover()` returning
`IEnumerable<MigrationPackageRegistration>`.

Add `IMigrationProvider.Configure(IServiceCollection services, string connectionString)` and `SqliteMigrationProvider`; configure native core and one matching
SQLite processor and generator. Other adapters can use native packages internally; do not bundle other providers. Empty connections and duplicate providers fail.
Default EF SQLite with null callback or only assembly selection keeps the default runner and `ConnectionStrings:DefaultConnection`; no implicit scan. An EF callback
without migration configuration keeps the current nonrelational/no-runner behavior; selecting assemblies with an EF callback requires explicit migration provider
and connection. Freeze options after the callback, snapshot package descriptors at host build, and reject invalid or inconsistent setup before adding services.
If an adapter fails after registering services, propagate the error and discard the builder. No new environment keys; settings are startup-only and
`migrateOnStartup` defaults to false.

Expose `IServiceCollection.AddPackageMigrations(params Type[] migrationTypes)` and `AddPackageMigrations(string packageId, params Type[] migrationTypes)` in
`Laravel/Database/MigrationServiceCollectionExtensions.cs`. The default derives the lowercase invariant assembly simple name, excluding extension and version,
and rejects mixed assemblies; the explicit stable ID permits multiple assemblies. Identical ID and type-set registration is idempotent; conflicting sets, empty sets,
invalid types, multiple origins for one type, and reserved `application` package ID fail before host build. Package registration before or after database setup
does not execute or reserve package types and does not require database setup. Package provider selection is explicit. Assembly renames require authors to supply the
original ID explicitly.

Use reserved origin `application`; package IDs and migration IDs are 1–200 lowercase ASCII letters, digits, `-`, `_`, or `.`. Numeric version, origin, and ID are
immutable after release. Native numeric order owns ordering; duplicate versions across distinct declarations fail before application schema changes with version,
origins, and IDs. Explicit application assemblies and application types form the executable catalog; packaged types do not execute.
Dependency ordering must be represented by author-chosen versions, not assembly or registration order. Application developers, not the framework, are responsible
for avoiding table and database-object conflicts between application and package migrations. Do not silently prefix, rewrite, or impose package schema isolation on
identifiers or raw SQL. Preserve and report native provider failures.

Configure native `IVersionTableMetaData` to name numeric history `migrations`, with FluentMigrator columns, not Laravel PHP history. There is no `VersionInfo`
adoption or backfill. Create `migration_identities` through provider-capable native APIs: unique 64-bit `version`, non-null `origin` and `migration_id` strings
of length 200. Before application schema work, validate the complete catalog and reservations using ordinal comparison. Before inserting any reservation, reject
applied native versions without an existing matching reservation; never infer ownership. Reject an existing version with different identity and an origin/ID
reserved under another version. Reserve all newly discovered versions using parameterized operations through the configured provider connection. On a uniqueness
conflict re-read that version and accept only exact identity; propagate other errors. Partial reservations may remain and are retryable; they are not applied history.
Keep reservations after rollback and native history cleanup. Cross-version validation requires the existing single-runner or held-lease discipline.

Use scoped `Laravel/Database/Internal/LaravelMigrationInformationLoader.cs` and `LaravelMigrationAdapter.cs`. Build a sorted version map locally and publish it
only after validation; resolve scoped migration instances through native DI. Bridge operation roots over native `IMigrationContext`, and return native `MigrationInfo`
with original version and metadata: direct `runner.Up` and non-attributed adapters do not record history. Preserve no-migrations behavior and native transactions.
Select only explicitly registered application assemblies and application migration types; exclude package migration types. Detect duplicate or missing version
attributes before caching the sorted map. Resolve the discovered scoped migration services from the runner scope so native DI owns disposal. Each native
`IMigration` bridge creates Laravel operation adapters over the native `IMigrationContext`, invokes Laravel `Up` or `Down`, and lets the native runner validate and
execute expressions. Use FluentMigrator `MigrationInfo`, not `NonAttributedMigrationToMigrationInfoAdapter` or direct `runner.Up`: the native `IsAttributed`
check records version history only for the former.

Replace the existing `WithDatabase<TContext>` native callback directly with `Action<MigrationOptions>? configureMigrations` in this slice. Do not add a temporary
entry point or compatibility overload. Migrate every controlled caller and existing meaningful test in the same slice. Preserve native-only integration tests by
setting up the native runner directly in test DI where needed, not through a public native configuration path. Separate hosts must not share discovery state,
registrations, or migration instances. Native runner resolution can deliberately bypass coordination; document the coordinator boundary.

```csharp
public ApplicationBuilder WithDatabase<TContext>(
    Action<DbContextOptionsBuilder>? configure = null,
    Action<MigrationOptions>? configureMigrations = null,
    bool migrateOnStartup = false) where TContext : DbContext
```

## Failure behavior

F1 is high severity and proved: applied versions are ordered descending, but native rollback skips versions absent from discovery. Before both `RollbackAsync` and
`RollbackToVersionAsync`, reject any applied version missing from the executable catalog under the held lease; leave history and schema unchanged and identify the
missing version. Apply retains native pending semantics. Test command rollback and both coordinator APIs with a removed newer declaration, unchanged older schema
and history, and successful retry after restoration. The published declaration case is verified when publication exists.

Reject duplicate, missing, invalid, or historical identity conflicts before application schema operations. Propagate discovery, activation, provider, adapter,
reservation, generator, SQL, and cleanup errors without false success; preserve operation and cleanup failures. Keep the lease through runner and scope disposal.
Cancellation and lease loss are checked before and after synchronous execution, not claimed to interrupt it. At command/startup failure boundaries log once with a
static structured template, affected numeric version and validated origin/ID when available, without exception text, SQL, or connection strings. Keep the original
exception available to coordinator callers and `CommandApplication.Error`.

## Steps

1. Check the branch and main branch as specified above. Run `dotnet restore Laravel.sln`, `dotnet build Laravel.sln --no-restore`, and
   `dotnet test Laravel.Tests/Laravel.Tests.csproj`. Stop and fix any failure before implementation.
2. **Done:** `docs/standards/policies/schema-migrations.md` already preserves append-only history, permits forward-only migrations, and requires documented recovery
   when rollback fails. Keep the severity entry in `docs/standards/policies.md` accurate if the policy classification changes.
3. Complete existing `Laravel/Database/Migration.cs`, `MigrationVersionAttribute.cs`, and `IMigrationProvider.cs`; add `MigrationOptions.cs` and `SqliteMigrationProvider.cs` with the
   declaration, metadata, discovery, and provider contracts above. `UseProvider` rejects an empty connection or a second provider; an adapter configures native
   services once. Verify options-callback and validation failures occur before database registration; propagate adapter registration failures and discard the builder.
4. Add the internal versioned loader, native migration bridge, package registration, and identity reservation under `Laravel/Database/`. Connect them in
   `Laravel/Foundation/ApplicationBuilder.cs` and `Laravel/Database/MigrationCoordinator.cs`; keep the coordinator as the common execution boundary and reserve
   identities while the lease is held before native migration execution. Remediate F1 by rejecting rollback when an applied version is
   missing from the combined catalog in both `RollbackAsync` and `RollbackToVersionAsync`, before invoking native rollback.
   Configure native version-table metadata to name the history table `migrations`.
   Translate version, description, native transaction behavior, and breaking-change metadata; reject duplicates before application schema changes. Preserve default
   SQLite and nonrelational/no-runner behavior. Replace the native callback on `WithDatabase` with the owned callback and install the owned loaders there.
   Migrate all controlled callers and meaningful tests now, including `DatabaseRegistrationTests`, `MigrationRunnerTests`, `DatabaseCommandTests`, and
   `MigrationCoordinationTests`; preserve their ordering, transaction, failure, generator, cancellation, lease, and disposal assertions. Existing command and
   coordination tests inject `IMigrationSourceItem` probes; the owned loader does not consume that native discovery path, so move their triggers to owned catalog,
   migration, or scoped-disposal fixtures and assert the same observable outcomes. Keep meaningful native integration tests via isolated direct test-only native DI
   setup, including tests needing operations not exposed until later slices, not a public compatibility path. Keep `VersionInfo` expectations only in those
   independent native tests; owned-path tests assert `migrations`.
   Simplify the complex binary expression in `MigrationServiceCollectionExtensions.ValidateTypes` without changing validation behavior.
5. Implement Laravel-owned create-table, column and drop-table operation roots and their native adapters, including `Int64`, string length, identity, primary key, and
   nullability. Convert `Laravel.ExampleApp/Database/CreateItems.cs` and `Laravel.ExampleApp/Program.cs` to the new declaration and provider APIs. Preserve migration
   version `20261208001` and its exact up/down schema effects. The current `Program.cs` uses `Application.Configure(args)` and registers no database; replace that
   entry point with `Application.ConfigureCommands`, retain its providers and routes, and configure the database inside `ExampleServiceProvider.Register`:

   ```csharp
   return await Application.ConfigureCommands(args, builder =>
   {
       builder.WithProvider<ExamplePackageServiceProvider>()
           .WithProvider<ExampleServiceProvider>()
           .WithRoutes<WebRoutes>()
           .WithRoutes<ApiRoutes>(prefix: "/api");
   }).RunAsync();
   ```

   ```csharp
   public override void Register(ApplicationBuilder builder)
   {
       builder.AddSingleton<ExampleGreeting>();

       builder.WithDatabase<ExampleContext>(configureMigrations: options =>
           options.ScanAssemblyContaining<CreateItems>());
   }
   ```

   Add the necessary database namespace imports. Keep provider selection in the entry point, and update the example and library README with runnable configuration.
   Update `Laravel.Tests/ExampleAppTests.cs` and existing `Laravel.Tests/Foundation/ServiceProviderTests.cs` callers to supply a valid isolated SQLite connection
   in configuration before selecting `ExampleServiceProvider`; keep their existing route and lifecycle assertions.
6. In `Laravel.Tests/DatabaseRegistrationTests.cs` and `Laravel.Tests/MigrationRunnerTests.cs`, add native history, migration class activation and
   disposal, duplicate/missing metadata, default and explicit SQLite provider, callback failure, nonrelational/no-runner, duplicate provider, and empty connection
   tests. Test apply, repeat no-op, rollback and reapply on isolated real SQLite databases. Verify native history is stored in `migrations`.
   Verify separate owned hosts isolate discovery, histories, and migration instances, and retain native integration tests with direct test-only setup.
   Register package migrations before and after database setup and verify they do not execute, create reservations, or require database configuration.
   Register through selected application and package service providers in both orders; assert their `Register` methods run before host build and their `Boot` methods
   run in selection order before migrations. Test duplicate package registration, conflicting type sets for one package, duplicate numeric versions in the executable
   catalog, an existing reserved version with a different identity, the same origin and migration ID claiming another version, retention after rollback, identity
   mismatches, missing reservations for applied versions, interrupted reservations, and retry with matching identity. Test F1 by removing a newer applied application
   migration from the executable catalog: command rollback and both coordinator rollback APIs must fail without reverting the older migration or changing history;
   restore the declaration and verify rollback succeeds. No rejected case may change application schema. Confirm that the native history is named `migrations` and has
   FluentMigrator's columns rather than Laravel PHP's columns. Test assembly-derived IDs, lowercase normalization, rejection of mixed assemblies by the default
   overload, explicit IDs spanning assemblies, and equivalent default and explicit registrations.
7. Run `dotnet test Laravel.Tests/Laravel.Tests.csproj` and `dotnet build Laravel.sln --no-restore`. The slice is complete only when the example, command, and
   explicit coordinator use the new API and all tests pass. Test `MigrationOptions.EnableAutomaticDiscovery()` throws the specified `NotImplementedException`
   before changing service registrations; the discovery-provider contract is present but no built-in provider or discovery mechanism is registered.

## Verification

Run `dotnet test Laravel.Tests/Laravel.Tests.csproj`, `dotnet build Laravel.sln --no-restore`, and
`qlty smells --all Laravel/Database/MigrationServiceCollectionExtensions.cs`. The example, command, and explicit coordinator must use the owned API and all tests
pass. Use isolated SQLite databases and existing test support; no bespoke runner. Remove the baseline complex binary expression in `ValidateTypes`.

## Documentation

Update `Laravel/README.md` and `Laravel.ExampleApp/README.md` with runnable provider registration and SQLite configuration, native numeric history, identity
reservations, and recovery. Explain stopping writers, backing up, comparing applied versions and reservations with deployed declarations, restoring missing
declarations, and verified database-specific reconciliation; never recommend deleting history or reservations to bypass a conflict.

## Acceptance Criteria

- The example applies, repeats without changes, rolls back, and reapplies through the coordinator using native `migrations` history.
- F1 is blocked for command and both coordinator rollback APIs; schema and history stay unchanged on rejection and retry succeeds after restoration.
- Registration, identity, failure, provider lifecycle, migrated meaningful tests, and native integration tests above pass, as do the test project and required build.
- The public native callback is replaced in this slice, all controlled callers compile, and the assigned Qlty smell is removed.

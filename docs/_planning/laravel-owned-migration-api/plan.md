# Laravel-owned migration API

## Goal

Give application and package developers Laravel-owned migration declarations, schema and data operations, and provider configuration without exposing
FluentMigrator types in those APIs. FluentMigrator 8.0.1 remains the internal execution engine and owns numeric version history, ordering, rollback, SQL generation,
and transactions. Replace the current source API, use `migrations` for native numeric history, protect package identities, and retain coordinated execution.

## Fragility audit report

**Scope and result:** Reviewed database registration and provider selection, migration discovery and version metadata, command/startup entry points, the coordinator's
lease and scope lifetime, native runner and history, existing tests, the example, and package migration contributions. One high-severity failure was accepted:
rollback can select an older available migration after an applied published migration disappears. The current Qlty baseline has one assigned smell described below.
No live non-SQLite database was available.

**Evidence-backed skips:** `Laravel/Foundation/ApplicationBuilder.cs:27–63` registers a scoped EF context and configures the selected native runner; failure and
duplicate registration tests exist in `Laravel.Tests/DatabaseRegistrationTests.cs`. `Laravel/Database/MigrationCoordinator.cs:30–97` acquires the optional lease before resolving the runner,
keeps it through scoped disposal, checks loss and cancellation, and preserves operation and cleanup errors. Existing command, startup, and coordination tests exercise
those boundaries. Keep the coordinator as the one execution owner.

**Coverage and review lenses:** Registration and provider selection are covered by `Foundation/ApplicationBuilder.cs:27–63` and `DatabaseRegistrationTests.cs`; command and startup
dispatch and reporting by `CommandApplication.cs:15–159` and `DatabaseCommandTests.cs`; lease and cleanup by `MigrationCoordinator.cs:19–97` and
`MigrationCoordinationTests.cs`; native discovery, ordering, history, and failure behavior by `MigrationRunnerTests.cs` and the pinned runner source below. The
example's declaration is in `Laravel.ExampleApp/Database/CreateItems.cs`; `Program.cs` currently configures neither a database nor command mode. Package publication
and owned adapters don't exist yet, so their proposed failures are covered by the target failure paths and slice tests rather than presented as current-code findings.
Outage readiness requires the safe identity signal and recovery guidance below. Deletion-first and simplicity review retain the native runner and existing coordinator:
removing either would add an execution or coordination owner, and removing reservations would lose the required historical identity protection. Slice 1 replaces
the native callback directly and migrates controlled callers and meaningful tests; native execution and native integration coverage remain.

**Proved dependency contracts and rejected speculative candidates:** FluentMigrator 8.0.1 `MigrationSource.GetMigrations` selects native `IMigration` types and
activates them through DI. `DefaultMigrationInformationLoader.LoadMigrations` sorts numeric versions and rejects duplicates. The native runner records and deletes
history only for attributed/versioned `IMigrationInfo`; `Up(IMigration)` uses `NonAttributedMigrationToMigrationInfoAdapter` and does not record a version.
`Rollback` intersects applied versions with discovered versions. A Laravel-only class therefore needs the versioned bridge below.

**F1 — high, proved, high confidence:** With an applied version missing from native discovery, native `Rollback(1)` can skip that missing migration and revert an
older migration instead. The future published-migration case becomes change-relevant because published package sources can be independently removed from the
application. The reachable path is command or explicit rollback →
`MigrationCoordinator.RollbackAsync` → FluentMigrator 8.0.1 `MigrationRunner.Rollback`; its lookup skips versions absent from the discovered map and takes the first
remaining entry. `VersionInfo.AppliedMigrations()` orders those entries descending. Before rollback, reject an applied version missing from
the combined catalog; leave history and schema unchanged and identify the missing version. Apply still uses native pending-version semantics. Apply this guard to both
`RollbackAsync` and `RollbackToVersionAsync`, and thus to command rollback, at the coordinator boundary under the held lease. Slice 1 owns F1. The existing
coordinator remains the single execution owner; adding the check there is simpler
than replacing native rollback. Test command and direct rollback, a removed published declaration, unchanged tables and history, and successful retry after restoration.
See [runner](https://github.com/fluentmigrator/fluentmigrator/blob/v8.0.1/src/FluentMigrator.Runner.Core/MigrationRunner.cs) and
[version order](https://github.com/fluentmigrator/fluentmigrator/blob/v8.0.1/src/FluentMigrator.Runner.Core/Versioning/VersionInfo.cs).

**Rejected speculation:** An adapter that drops versions or escapes the lease does not exist yet; don't report that hypothetical as a current-code finding.

**Direct-replacement resync:** `ApplicationBuilder.WithDatabase` still accepts the native callback, and the new declarations and package descriptors are not
connected to it. `CommandApplication` dispatches command rollback to the coordinator, which resolves the native runner inside its scope and lease; both coordinator
rollback methods currently call the runner without a catalog guard. The pinned runner filters unavailable applied versions in both rollback methods. F1 remains
unfixed: the future published declaration is a target scenario, not an existing publication implementation. Direct replacement removes a compatibility path but
does not remove the required guard or change its error boundary. No additional current-code failure in the new unwired types met the change-relevance and proof gates.

**Change-scoped coverage:**

- **Registration and provider selection:** `Laravel/Foundation/ApplicationBuilder.cs:27–63` and `Laravel.Tests/DatabaseRegistrationTests.cs` cover the existing
  native callback, which Slice 1 replaces directly. Owned-provider failures are target contracts.
- **Service-provider lifecycle:** `ApplicationBuilder.cs:65–115,198–247` calls `Register` during selection and `Boot` only after native host build;
  `Laravel.Tests/Foundation/ServiceProviderTests.cs` covers poisoned builders, boot ordering, and host disposal on boot failure. Publication is new, so a missing
  registration caused by placing it in `Boot` is a target-flow risk, not a proved current failure. Register migration descriptors in `Register`, test publication
  without boot, and preserve the existing registration and cleanup boundaries.
- **Command and startup:** `Laravel/CommandApplication.cs:16–74,78–163` and `Laravel.Tests/DatabaseCommandTests.cs` cover existing coordinator dispatch and
  failure reporting. Publication has no implementation to audit yet.
- **Coordination and cleanup:** `Laravel/Database/MigrationCoordinator.cs:19–97` and `Laravel.Tests/MigrationCoordinationTests.cs` cover lease, scope, cancellation,
  and cleanup paths. F1 must be guarded inside this boundary.
- **Discovery and applied history:** `Laravel.Tests/MigrationRunnerTests.cs` and the pinned runner and version-order source linked above establish F1. Use a
  versioned bridge and avoid caching a partially validated catalog.
- **Example, package source, and analyzer:** `Laravel.ExampleApp/Program.cs`, `Laravel.ExamplePackage/ExamplePackageServiceProvider.cs`, and
  `Laravel.Generators/DuplicateMiddlewareAnalyzer.cs` show that the example lacks migration setup and package publication and migration diagnostics do not yet
  exist. Their proposed error paths and tests are specified below.

Remediate F1 in Slice 1 before publication in Slice 4. The audit found no live non-SQLite service; dialect-only checks do not establish live provider behavior.

**Target failure paths:** Reject duplicate, missing, invalid, or historically conflicting migration identity metadata before any application schema operation;
propagate discovery, activation, adapter, reservation, and generator exceptions to the existing command/startup or explicit coordinator boundary. Preserve native
transaction and partial-effect semantics; never write a success history entry when the native runner reports a failed migration. Keep the lease through runner and scope
disposal and retain both operation and cleanup errors.
On synchronous execution, cancellation and reported lease loss are checked before and after the run, not claimed to interrupt an in-progress migration.
For a missing applied migration or identity conflict, report the affected numeric version and validated origin and migration ID when available at the command or startup
failure boundary. Use a structured, static log template and do not log exception text, SQL, or connection strings. Keep the original exception available to explicit
coordinator callers and through `CommandApplication.Error`. Test these signals without duplicating failure reports.

**Simplification:** Use one internal versioned loader and thin operation adapters; reuse native FluentMigrator execution and applied history rather than writing a
second SQL generator, applied-history repository, migration loop, or synchronization mechanism. The identity reservation table is the user-selected exception: native
numeric history alone cannot detect historical ownership collisions. The public provider adapter supports independently supplied relational providers; do not add
per-provider branches, a service locator, or a general plugin framework.

## Out of scope

- Native FluentMigrator API source compatibility and `VersionInfo` data transition. No application has used the framework, as confirmed by the user.
- Automatic wrapping of arbitrary third-party or provider extensions. Provider authors implement the Laravel adapter contract; document provider-specific limitations.
- MongoDB schema migrations, database provisioning, new built-in non-SQLite providers, EF model generation, or Laravel PHP history compatibility.
- Changing existing migration command grammar, the coordinator's lease contract, startup default, cancellation semantics, or native host and routing behavior.
  The new `migrate:publish` command is in scope.

## Affected components

| Component                                                                    | Change         | Outcome                                                                                                             |
|------------------------------------------------------------------------------|----------------|---------------------------------------------------------------------------------------------------------------------|
| `Laravel/Foundation/ApplicationBuilder.cs`                                   | Modify         | Replace the public FluentMigrator builder callback with Laravel-owned provider and discovery configuration.         |
| `Laravel/Database/`                                                          | Add            | Own migration declarations, metadata, operation contracts, provider contract, and internal FluentMigrator adapters. |
| `Laravel/Database/MigrationCoordinator.cs`                                   | Modify         | Reserve and validate migration identities inside the existing lease before native execution.                        |
| `Laravel/CommandApplication.cs`                                              | Modify         | Publish package migration source without starting a server or running database migrations.                          |
| `Laravel.Generators/`                                                        | Modify         | Provide compile-time migration declaration diagnostics using the existing Roslyn analyzer infrastructure.           |
| `Laravel.ExampleApp/Database/CreateItems.cs`, `Program.cs`, `Providers/ExampleServiceProvider.cs` | Modify | Configure migrations through the selected application provider. |
| `Laravel.ExamplePackage/`                                                    | Modify         | Register a package migration and its embedded publication source through the existing opt-in provider.              |
| `Laravel.Tests/`                                                             | Modify and add | Verify native history, complete pinned capability coverage, providers, failures, commands, and leases.              |
| `docs/standards/policies/schema-migrations.md`, `docs/standards/policies.md` | Modify         | Distinguish framework capabilities from application policy and keep the policy index accurate.                     |
| `Laravel/README.md`, `Laravel/AGENTS.md`, root and example README, glossary  | Modify         | Document the new source contract, conversion, provider adapters, and recovery.                                      |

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

## Architecture

### Service-provider lifecycle and migration registration

The existing `ApplicationBuilder.WithProvider<T>()` constructs the provider and invokes `Register` immediately. `BuildAsync()` builds the native host, invokes
each selected provider's `Boot` in selection order, and then maps routes. Put all application and package migration registration, assembly selection, and migration
provider configuration in selected Laravel service providers' `Register` methods. The entry point selects those providers; it does not register migrations directly.
`Boot` runs after the native service container is built and must not add migration registrations, select migration assemblies, or configure a migration provider.
Keep actual migration execution in the coordinator, command, or opted-in startup path, not in either provider lifecycle method.

The application provider registers its database and migration options in `Register`. A package provider registers its migration types and publication sources there,
using the service collection extensions below. Package and application providers may be selected in either order before host build; collect the final package
descriptors after all selected providers have registered. Keep the existing provider construction, duplicate-selection, poisoned-builder, boot-order, and cleanup
contracts. Do not introduce a second provider lifecycle or automatic discovery.

`migrate:publish` invokes application configuration, which selects providers and runs their `Register` methods, but never builds a host and therefore never calls
`Boot`. It reads the resulting registration descriptors directly. Provider registration failure reaches the existing command error boundary before publication writes
files. Test both provider orders, provider registration failure, and that publication does not call `Boot`; migration commands and opted-in web startup must run after
provider boot and retain the existing coordinator and lease boundaries.

### Package migration decisions

Packages expose a Laravel service provider whose `Register` method contributes their Laravel-owned migrations. Installing a package alone does not select its
provider or register migrations. Define `MigrationPackageRegistration(string PackageId, IReadOnlyList<Type> MigrationTypes)` and
`IMigrationDiscoveryProvider.Discover()` returning `IEnumerable<MigrationPackageRegistration>` as Laravel-owned contracts, and add
`MigrationOptions.EnableAutomaticDiscovery()` as a reserved API. Do not implement or invoke a discovery mechanism in this plan. Calling the method always throws
`NotImplementedException` with a descriptive message in this release, even if a provider is registered; it must never silently claim discovery is active.

Application migrations, including published package migrations compiled into the application, share FluentMigrator's numeric `migrations` history. Configure this
table name through the native version-table metadata API; the table retains FluentMigrator's schema and is not Laravel PHP history. This is a new framework with no
existing application data to transition, as confirmed by the user; no `VersionInfo` migration or adoption path is required. Preserve native execution and version history,
and store durable, stable framework-owned identity metadata mapping each reserved version to its immutable package or application origin and migration identity. Reject
collisions between registered migrations and historical identity mismatches before migration schema changes. A reservation is not an applied-version record.

Define `IServiceCollection.AddPackageMigrations(params Type[] migrationTypes)` and
`IServiceCollection.AddPackageMigrations(string packageId, params Type[] migrationTypes)` as Laravel-owned registration extensions in
`Laravel/Database/MigrationServiceCollectionExtensions.cs`. The default overload derives the package ID from the migration types' common assembly simple name
(`Assembly.GetName().Name`), without a `.dll` extension or assembly version, normalized to lowercase invariant before applying the ID validation below.
Require all types in a default registration to belong to the same assembly; reject mixed assemblies before host build. The explicit overload uses its supplied stable
ID without deriving it and permits migrations from multiple assemblies. Package authors must use the original derived ID explicitly before renaming an assembly so
the durable origin remains unchanged. Both overloads produce the same `MigrationPackageRegistration` and follow the same collision and idempotency rules.
A package provider calls one with its migration types in `Register`, so application and package setup stay together without requiring those types to be public.
Package registration works before or after the application provider's database registration and supplies the publication catalog; it does not add packaged types to the executable
migration catalog or activate them. The same package registration will serve future automatic discovery, which is not implemented in this plan. With discovery disabled,
the default, only application declarations, including published source, compiled into an explicitly selected application assembly or explicitly added as application
migrations can execute. After any
configured lease is acquired, the coordinator's runner scope validates the executable catalog and reads or writes identity reservations. Repeated registration of the same
package ID and identical type set is idempotent; the same ID with a different set fails. An empty set, invalid type, or the reserved `application` package ID fails before
host build. Explicit application assemblies retain `MigrationOptions.ScanAssemblyContaining<TMigration>()`. A type cannot be registered under multiple origins.
Registrations after host build are not observed. Package registration alone does not require database configuration or cause a host build failure; publication reads
registration descriptors without building a host.

Use `application` as the reserved origin for application migrations. Require a stable lowercase package ID and stable migration ID, each 1–200 ASCII
letters, digits, `-`, `_`, or `.`; reject uppercase and other characters before database changes. Define `MigrationVersionAttribute(long version, string migrationId)`;
authors must never reuse or change the numeric version, origin, or migration ID after release. Ordering remains native numeric order across all origins, and packages
must choose distinct versions. Duplicate numeric versions across distinct migrations fail with the version, origins, and migration IDs, before application schema
changes; don't silently select one. Dependency ordering must be represented by author-chosen versions, not assembly or registration order.

Create a framework-owned `migration_identities` reservation table with `version` as a unique 64-bit integer, and non-null `origin` and `migration_id` strings of
length 200. The first migration run reserves every discovered version before invoking the native runner. Read reservations and compare identifiers using ordinal
semantics; matching entries are
idempotent, and an existing version with a different identity fails before application schema changes. Keep reservations after rollback or package removal so an old
version cannot silently become another package's migration. A failed or interrupted reservation may leave reservations, but never marks a migration applied; retrying
the same identity is safe. If an applied native version has no reservation, fail and require operator reconciliation; do not infer ownership. The `migrations` table
remains the only source of applied status and native rollback. Initialize both metadata tables through provider-capable native APIs, not hard-coded SQLite SQL.
Also reject an origin and migration ID already reserved under a different version. Compare identity fields with ordinal semantics rather than relying on the
database's collation. Keep the existing single-runner or held-lease requirement for this cross-version check.
Existing single-runner and optional held-lease requirements remain in force; the unique version constraint rejects concurrent conflicting reservations.
Create, read, and write reservations through the configured native provider and its connection, not a second independent SQLite connection. Before inserting any
reservation, read existing native applied versions and reject any applied version without an existing matching reservation; never retroactively claim it. Validate the
whole discovered catalog and all existing reservations before application schema work. Insert each new reservation with a parameterized provider operation; on a
uniqueness conflict, re-read that version and accept it only when both stored identity fields match exactly. Propagate any other error. An interrupted or partial
reservation set never counts as applied and must be safe to retry. Never delete a reservation as part of rollback or native history-table cleanup.

Application developers, not the framework, are responsible for avoiding table and database-object conflicts between application and package migrations. Do not
silently prefix, rewrite, or impose package schema isolation on identifiers or raw SQL. Preserve and report native provider failures.

Packages can supply migration C# source for publication. A framework command copies selected source files into the consuming application's project without
overwriting existing files. The developer must rebuild and select the application's migration assembly before the copied source can run. The published declaration
retains the package ID, migration ID, and numeric version in the shared history and reservation table rather than becoming an application-origin migration.
Package types are not executable in this release, regardless of whether source has been published. Developers must not change an already-applied migration's effects;
add a new migration for schema changes. Rollback uses the published `Down`, so the application developer must verify it matches the deployed schema.

Packages opt into publishing source separately from registering migration types: define
`AddPackageMigrationSources(string packageId, params MigrationSource[] sources)` alongside `AddPackageMigrations`. `MigrationSource` is a Laravel-owned record
containing numeric version, stable migration ID, resource assembly, and embedded resource name. Package authors embed publishable UTF-8 `.cs.txt` templates in their
package assembly, exclude them from `Compile`, and register them with the same stable IDs as the package migrations. Templates declare a unique application-side
namespace and class, retain
`[MigrationVersion(version, migrationId)]`, and add `[PublishedMigration(packageId)]`; no generated or copied source may collide with the package class's full name.
Duplicate source registrations with identical descriptors are idempotent; conflicting identities, versions, resource names, or missing package migrations fail
before any file is written.

Add `migrate:publish --package <packageId> --project <projectDirectory>` to the existing command-aware entry point. Invoke application configuration, then inspect
package registration descriptors directly on `NativeBuilder.Services` without building the host, resolving services, or mapping routes. The framework command never
starts a server, resolves a runner, acquires a migration lease, or accesses the database; application-supplied configuration remains responsible for its own effects.
Register it with Spectre's typed `AddAsyncDelegate<PublishMigrationSettings>` and required package/project options. Reject missing, empty, repeated, or unknown options
before invoking configuration; help succeeds without invoking configuration. Pass native host arguments after the application-level `--` unchanged. Configuration,
resource, and file failures set `CommandApplication.Error`, return a nonzero exit code, and report once without logging secrets.
Copy all registered sources for that package to `<projectDirectory>/Migrations/Packages/<packageId>/<version>_<migrationId>.cs`. Require an existing project
directory with a `.csproj`; reject missing packages/resources, invalid IDs, paths escaping the project, and existing symlink/reparse-point path components or targets.
For publication, additionally reject `.` and `..`, trailing-dot components, and Windows reserved device names including names with extensions on every platform;
registration identity remains unchanged. Validate normalized paths remain under the project, fully read all embedded resources, validate strict UTF-8 while preserving
their original bytes, and dispose input streams before creating any output. Any preflight or resource error produces no output files.

Report and skip existing regular files without overwriting them, and copy missing files so package upgrades can publish new migrations. Create output files with
create-new semantics. If a create, write, flush, or dispose operation fails, stop with a nonzero result, preserve operation and disposal errors, and report every file
and directory created by this invocation, including incomplete files. Never delete files or directories automatically on failure: paths can be replaced by another
process. Document inspection and manual removal before retry. Publication assumes the application developer controls the project directory and that no untrusted
process changes its path components concurrently. Path and reparse-point checks reject static unsafe paths but are not a cross-platform security sandbox against
concurrent directory replacement. No host exists to dispose on this command path. Do not rewrite the application's `.csproj`; document that projects with default
compile items disabled must explicitly include the copied files before rebuilding.

On rebuild, application assembly scanning finds `[PublishedMigration(packageId)]` declarations. For each package origin and migration ID, validate the published
declaration against any registered package migration and existing reservation; do not add the packaged declaration to the executable catalog. Reject multiple
published declarations for one identity, version mismatches, and collisions with unrelated migrations before schema changes. A
published declaration may remain selected after its package is removed; its explicit origin and identity must still match any reservation. If no reservation exists
and the version is not already applied, create the normal reservation for that published declaration. If a version is applied without a reservation, fail as above.
Source-resource registration is validated by the publish command, not required for later discovery of an already-published declaration. If an applied published
declaration is unavailable, F1 blocks rollback even if its package remains registered. Native applied history is never modified merely by publication.

Use the existing Roslyn analyzer infrastructure for early, local feedback: add `Laravel.Generators/MigrationDeclarationAnalyzer.cs` with `LARAVEL003` for malformed
stable migration IDs or invalid published-declaration attributes and `LARAVEL004` for duplicate published identities in one compilation. Deduplicate partial type
symbols. Keep runtime registration, cross-assembly duplicate checks, and database-history validation authoritative; the analyzer must not imply that it sees other
packages or implement automatic package discovery. Add generator-driver tests and document diagnostics in `Laravel.Generators/README.md`. Do not add a runtime Roslyn
dependency or run an analyzer-release-tracking update.

For example, a package owns the opt-in:

```csharp
public sealed class ExamplePackageServiceProvider : ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
        builder.NativeBuilder.Services.AddPackageMigrations(typeof(CreateWidgets));
    }
}

[MigrationVersion(20261208001, "create_widgets")]
internal sealed class CreateWidgets : Migration
{
    public override void Up(MigrationOperations operations) { /* create schema */ }
    public override void Down(MigrationOperations operations) { /* reverse schema */ }
}
```

The entry point selects `ExamplePackageServiceProvider` with `WithProvider<ExamplePackageServiceProvider>()`; the application service provider selects its own
migration assembly in `MigrationOptions`. The framework derives the package ID from `CreateWidgets`' assembly; source registrations and publication use that same
derived ID. The framework doesn't add the package solely because its assembly is installed. The placeholder method bodies above show the API boundary, not a complete
implementation.

### Migration declarations and versioned discovery

Add a public abstract `Laravel.Database.Migration` with `Up(MigrationOperations operations)` and `Down(MigrationOperations operations)` and a public
`MigrationVersionAttribute(long version, string migrationId)` in `Laravel/Database/`. The attribute also carries optional description, transaction behavior, and
breaking-change metadata
using Laravel-owned types. Version values, including existing `20261208001`, are unchanged. Migration classes never inherit, return, accept, or reference a
`FluentMigrator` type. `MigrationOperations` exposes the Laravel-owned operation roots described below.

Also provide Laravel-owned equivalents for pinned built-in migration declaration forms and metadata: timestamped versions, tags and tag behavior, traits,
auto-reversing, forward-only, automatic embedded-script migrations, maintenance stages, and profiles. Translate their options and filtering into native runner
semantics without inventing another execution engine. Forward-only rollback fails explicitly as the native form does; automatic reversal delegates to native
expression reversal and propagates errors for irreversible expressions. Preserve the original migration type and assembly where native naming and embedded-script
lookup require them. The user explicitly directed that the application-specific reversibility policy not restrict framework capabilities.

Add a Laravel-owned `MigrationOptions` with `ScanAssemblyContaining<TMigration>()`, `AddMigration<TMigration>()`, and
`UseProvider(IMigrationProvider provider, string connectionString)`. The explicit type method adds one application declaration without scanning its assembly. The
application service provider configures it in `Register` through `WithDatabase<TContext>(..., Action<MigrationOptions>? configureMigrations = null, ...)`. Freeze migration options after their
configuration callback, and snapshot package registrations when the host is built so registrations before or after `WithDatabase` are included. With default EF SQLite,
a null callback or a callback that only selects assemblies keeps the default SQLite runner and connection; no
implicit scan is introduced. With an EF callback, no migration configuration retains current nonrelational/no-runner behavior, while selecting migration assemblies
requires an explicit provider and connection. Explicit provider configuration owns the independent migration connection; use the same database connection string as EF
when both must target the same database. Validate empty connections, duplicate provider selection, invalid assembly inputs, and inconsistent migration setup before
adding services. If an adapter throws after it starts registering services, propagate the error and discard the builder; do not log connection strings.

Add `IMigrationProvider.Configure(IServiceCollection services, string connectionString)` in `Laravel/Database/` and a built-in `SqliteMigrationProvider`. Its
implementation configures FluentMigrator core and SQLite runner with that connection. Other provider adapter authors can reference their FluentMigrator runner package
inside their adapter, but consuming application configuration and the public adapter signature use only Laravel and .NET types. No new MySQL, PostgreSQL, SQL Server,
or Oracle runtime package is bundled. The adapter owns exactly one matching native processor and generator and must propagate configuration failures.

For Laravel-owned registrations, register an internal scoped `LaravelMigrationInformationLoader` as FluentMigrator's `IMigrationInformationLoader`. Use the per-host
catalog of explicitly registered application assemblies and application migration types, including published declarations; exclude registered package migration
types. Direct maintenance and profile declarations to their own loaders. Produce a sorted
version map and
detect duplicate or missing version attributes on versioned declarations before caching it. Build the map locally and publish it only after successful validation so
an exception cannot leave a partially cached list. Resolve the discovered scoped migration services from the runner scope so native DI owns disposal. Each internal
native `IMigration` bridge creates Laravel operation adapters over the native
`IMigrationContext`, invokes the Laravel `Up` or `Down`, and lets the native runner validate and execute expressions. Produce FluentMigrator `MigrationInfo` with the
original numeric version and translated metadata, not `NonAttributedMigrationToMigrationInfoAdapter` or direct `runner.Up`: FluentMigrator's `IsAttributed` check
records version history only for the former. Reject duplicate versions before native schema execution; preserve the runner's no-migrations behavior.

Use the same native `IMigrationRunner`, version selection, transaction settings, and native rollback behavior after the missing-catalog guard. Configure native
`IVersionTableMetaData` so its table
is named `migrations`; retain FluentMigrator's native columns and numeric semantics. It is not Laravel PHP's history schema. Do not add a `VersionInfo` data transition.
The direct native runner remains an implementation detail and can bypass the coordinator if deliberately resolved from native DI; application guidance uses only
`MigrationCoordinator`, commands, and startup. No wrapper can hide transitive packages from a caller intentionally using native DI.

Slice 1 replaces the existing `WithDatabase<TContext>` native callback directly with `Action<MigrationOptions>? configureMigrations` and installs the owned loaders.
Migrate all controlled callers and meaningful tests in the same slice. No temporary entry point, compatibility overload, or dual-path tests are needed because the
framework has never shipped. Preserve meaningful native integration tests through direct test-only native DI setup. Separate owned hosts must not share registrations,
discovery state, or migration instances. Native execution remains internal and uses `migrations` and `migration_identities`.

Place the native-only bridge in `Laravel/Database/Internal/LaravelMigrationAdapter.cs` and the scoped version loader in
`Laravel/Database/Internal/LaravelMigrationInformationLoader.cs`. Place native provider and operation adapters in the same `Internal/` directory. Bridge
Laravel-owned maintenance and profile declarations through internal `LaravelMaintenanceLoader` and `LaravelProfileLoader` implementations of FluentMigrator's
corresponding loader interfaces. The maintenance loader returns native migration metadata for the requested stage; the profile loader applies the selected profile
through the native runner. Both resolve Laravel declarations from the same scope. Preserve configured filters and selection semantics rather than passing all
declarations to every native phase.

### Full pinned migration operations

Provide Laravel-owned typed roots and staged builders in `Laravel/Database/` for every **built-in migration declaration capability** of FluentMigrator 8.0.1.
The authoritative pinned contract is [FluentMigrator 8.0.1 source](https://github.com/fluentmigrator/fluentmigrator/tree/v8.0.1/src), especially
`src/FluentMigrator.Abstractions/Builders/`, plus `MigrationBase` and `Migration`. Each public root, overload, fluent stage, and option has an equivalent
Laravel-owned signature. Use public interfaces and enums owned by Laravel or .NET types; never expose a FluentMigrator namespace, base class, generic argument,
attribute, callback, return type, or property through these migration or configuration APIs. Internal adapters hold the native typed builder and forward each call
exactly once, translating arguments, return stages, enums, exceptions, and metadata without emitting provider SQL.

The pinned inventory includes:

- `Create`: schemas, tables and columns, named and convention-named primary keys, unique constraints, foreign keys, indexes, and sequences.
- `Alter`, `Rename`, and `Delete`: tables, columns, defaults, keys, constraints, indexes, schemas, sequences, and data, with the built-in schema and existence
  options. Preserve all staged column type, length, precision, nullability, identity, default, description, foreign-key, cascade, and index-order options.
- `Insert` and `Update`: built-in row, set, filter, and schema options. Preserve value and null semantics without interpolating application values into SQL.
- `Execute`: SQL, parameter-substitution overloads, files, embedded resources, and connection/transaction callbacks. Distinguish native script-text substitution
  from database parameter binding; never advertise substitution as parameterized SQL. Application-supplied values must use database parameters through a typed
  connection callback, following `docs/standards/policies/data-access.md`.
- `Schema` inspection and `IfDatabase`: all built-in schema, table, column, index, constraint, and sequence existence checks; database-name and predicate conditions,
  their nested roots, and delegated actions. Execute and inspect at the same native expression-collection/execution stage as the corresponding pinned API.

Build a checked-in mapping inventory in the tests, not a second runtime behavior engine: for each public member and overload reachable from the pinned roots, record the
Laravel equivalent and its native target. A reflection-based xUnit parity test compares the inventory with the pinned built-in contracts and fails for unmapped members,
leaked FluentMigrator public signatures, or missing overloads. Exclude arbitrary third-party extensions from this pinned built-in inventory, not individual inconvenient
built-ins. Use focused behavior tests for every operation family and modifier; reflection alone is not behavior proof. No dynamic invocation, runtime code generation,
or copying third-party source into the project.

### Lifetime and failure boundaries

The application-owned migration instance and internal bridge live within the native runner scope. Do not store active native contexts in singleton or static state.
Keep catalog validation, activation, expression collection, execution, and scoped disposal within the existing coordinator lease; type inspection for DI registration
occurs before host build as specified above. Callback, provider, activation, native
generator, SQL, and cleanup errors propagate without false success; preserve both operation and cleanup errors. Commands and startup log at their existing boundary
without SQL, credentials, or duplicate reports. Existing synchronous cancellation and lease-loss behavior and nontransactional recovery guidance remain unchanged.

## Implementation steps

### Slice 1 — Run a Laravel-owned migration

Observable result: the example's Laravel-owned migration applies and rolls back against SQLite through the existing coordinator and native `migrations` history.

Current partial work: `docs/standards/policies/schema-migrations.md` is amended; `Migration.cs`, `MigrationOperations.cs`, `MigrationVersionAttribute.cs`,
`IMigrationProvider.cs`, `MigrationPackageRegistration.cs`, and `MigrationServiceCollectionExtensions.cs` exist but are unwired. Verify and complete them;
`MigrationOptions`, `SqliteMigrationProvider`, the bridge, loader, and reservation implementation are absent. Follow the code-style policy: separate logically grouped
statements with blank lines, including test setup, actions, and assertions. The current Qlty scan reports a complex binary expression in
`MigrationServiceCollectionExtensions.ValidateTypes`; simplify it without changing validation and run the affected-path scan in this slice.

1. Check the branch and main branch as specified above. Run `dotnet restore Laravel.sln`, `dotnet build Laravel.sln --no-restore`, and
   `dotnet test Laravel.Tests/Laravel.Tests.csproj`. Stop and fix any failure before implementation.
2. **Done:** `docs/standards/policies/schema-migrations.md` already preserves append-only history, permits forward-only migrations, and requires documented recovery
   when rollback fails. Keep the severity entry in `docs/standards/policies.md` accurate if the policy classification changes.
3. Complete existing `Laravel/Database/Migration.cs`, `MigrationVersionAttribute.cs`, and `IMigrationProvider.cs`; add `MigrationOptions.cs` and `SqliteMigrationProvider.cs` with the
   declaration, metadata, discovery, and provider contracts above. `UseProvider` rejects an empty connection or a second provider; an adapter configures native
   services once. Verify options-callback and validation failures occur before database registration; propagate adapter registration failures and discard the builder.
4. Add the internal versioned loader, native migration bridge, package registration, and identity reservation under `Laravel/Database/`. Connect them in
   `Laravel/Foundation/ApplicationBuilder.cs` and `Laravel/Database/MigrationCoordinator.cs`; keep the coordinator as the common execution boundary and reserve identities while the
   lease is held before native migration execution. Remediate F1 by rejecting rollback when an applied version is missing from the
   combined catalog in both `RollbackAsync` and `RollbackToVersionAsync`, before invoking native rollback.
   Configure native version-table metadata to name the
   Laravel-owned path's history table `migrations`.
   Translate version, description, native transaction behavior, and breaking-change metadata; reject duplicates before application schema changes. Preserve default
   SQLite and nonrelational/no-runner behavior. Replace the native callback on `WithDatabase` directly and install owned loaders there. Migrate every controlled caller
   and meaningful test in this slice, including registration, runner, command, and coordination tests; preserve ordering, transaction, failure, generator,
   cancellation, lease, and disposal assertions. Existing command and coordination tests inject `IMigrationSourceItem` probes; the owned loader does not consume
   that native discovery path, so move their triggers to owned catalog, migration, or scoped-disposal fixtures and assert the same observable outcomes. Preserve native
   integration tests through isolated direct test-only native DI setup, including tests needing operations not exposed until later slices. Keep `VersionInfo` expectations
   only in those independent native tests; owned-path tests assert `migrations`.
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
   tests. Test apply, repeat no-op, rollback and reapply on isolated real SQLite databases. Verify native history is stored in `migrations`. In separate hosts, verify
   owned hosts isolate discovery, histories, and migration instances, and retain native integration tests using direct test-only native setup.
   Register package migrations before and after database setup and verify
   they do not execute, create reservations, or require database configuration. Register through selected application and package service providers in both orders;
   assert their `Register` methods run before host build and their `Boot` methods run in selection order before migrations. Test duplicate package registration,
   conflicting type sets for one package,
   duplicate numeric versions in the executable catalog, an existing reserved version with a different identity, the same origin and migration ID claiming another
   version, retention after rollback, identity mismatches, missing reservations for applied versions, interrupted reservations, and retry with matching identity.
   Test F1 by removing a newer applied application migration from the executable catalog: command rollback and both coordinator rollback
   APIs must fail without reverting the older migration or changing history; restore the declaration and verify rollback succeeds. No rejected case may change application
   schema. Confirm that the native
   history is named `migrations` and has FluentMigrator's columns rather than Laravel PHP's columns.
   Test assembly-derived IDs, lowercase normalization, rejection of mixed assemblies by the default overload, explicit IDs spanning assemblies, and equivalent default
   and explicit registrations. Test the assembly rename and its published migration history in Slice 4.
7. Run `dotnet test Laravel.Tests/Laravel.Tests.csproj`, `dotnet build Laravel.sln --no-restore`, and
   `qlty smells --all Laravel/Database/MigrationServiceCollectionExtensions.cs`. The slice is complete only when the example, command, and
   explicit coordinator use the new API and all tests pass. Test `MigrationOptions.EnableAutomaticDiscovery()` throws the specified `NotImplementedException`
   before changing service registrations; the discovery-provider contract is present but no built-in provider or discovery mechanism is registered.

### Slice 2 — Cover schema changes and inspection

Observable result: Laravel migration classes can express every pinned built-in schema, column, constraint, index, sequence, rename, and schema-inspection operation.

1. Complete the `Create`, `Alter`, `Rename`, `Delete`, and `Schema` roots and staged typed contracts under `Laravel/Database/`, including every pinned overload and
   option identified in the architecture inventory. Directly delegate to the matching native builder and preserve statement order, database-specific support, and
   exception behavior. Do not infer SQLite limitations for another provider.
2. Add the pinned-member mapping inventory and reflection parity checks in `Laravel.Tests/`. Cover every root, stage, overload, and native/Laravel type mapping for
   this slice; test signatures for leaked FluentMigrator types. Add real SQLite tests for supported create, alter, drop, rename, default, identity, index, constraint,
   inspection, and reversal paths. For operations unsupported by SQLite, verify delegation and native provider errors with existing MySQL and PostgreSQL test runner
   dependencies; distinguish SQL-generation/adapter tests from a live database test. Do not claim live support for an untested provider.
3. Test malformed names, invalid combinations, generator failure, unsupported provider operations, failure without false history, and rollback failure. Check that
   callbacks are invoked once and that user values do not become SQL text through wrapper interpolation.
4. Update `Laravel/README.md` with public schema examples, documented provider restrictions, and data-loss behavior. Rerun native integration and owned discovery
   regression tests, the test project, and build commands above.

### Slice 3 — Cover data, execution, and conditional operations

Observable result: Laravel migrations can use every pinned built-in insert, update, delete-data, SQL/script, connection callback, conditional, and inspection path.

1. Complete Laravel-owned `Insert`, `Update`, data-delete, `Execute`, and `IfDatabase` roots and nested stages under `Laravel/Database/`. Preserve every pinned
   overload, script parameter-substitution behavior, database predicates, native transaction/connection callback, and when native expressions execute. Expose only
   Laravel and .NET types, delegate to native objects internally, and preserve native execution errors. Document text substitution as distinct from bound parameters.
2. Extend the parity inventory and focused xUnit tests for each overload, null/value behavior, conditional true/false branch, SQL and script execution, embedded
   resource lookup, and connection callback. Embedded resources must resolve from the application migration's assembly, not the framework bridge assembly; test both
   partial-name success and missing/ambiguous resources against native semantics. Use parameterized ADO.NET commands when values enter SQL. Test missing scripts,
   callback exceptions, native execution failure, transactional rollback, nontransactional partial changes, and history outcomes on real SQLite.
3. Reuse existing test-support patterns and isolated databases; do not introduce a standalone test application or bespoke runner. Update the library README with safe
   SQL and script usage, callback lifetime, and native synchronous execution. Run the test project and build commands above.
4. Implement Laravel-owned timestamped versions, tags, traits, auto-reversing, forward-only, automatic script, maintenance, and profile declarations. Bridge
   maintenance and profile discovery through their native loaders rather than treating them as versioned migrations; preserve native ordering, tags, profiles, and
   transaction behavior. Add tests for version calculations, filtering, trait lookup, maintenance stages, profile execution, native reverse failure, forward-only
   rollback failure, and resource lookup from the original migration type. Rerun native integration and owned discovery regression tests, the test project, and build.

### Slice 4 — Publish and select package migrations

Observable result: an opted-in package can publish a migration source file; after rebuild and application assembly selection, the published declaration runs.

1. Add the publication metadata, `[PublishedMigration]` attribute, and `AddPackageMigrationSources` registration under `Laravel/Database/`. In
   `Laravel.ExamplePackage/ExamplePackageServiceProvider.cs`, register the package migrations and sources in `Register`, preserving its existing services and routes.
   Define a package-side example resource with the same stable identity as its packaged declaration and a distinct application-side type name. Update the loader to include the published
   declaration, enforce exact origin/version/ID matching, and allow the published declaration to remain after package removal.
2. Add `migrate:publish` to `Laravel/CommandApplication.cs` and implement source copying under `Laravel/Database/` using the publication contract above. Parse and
   validate options before invoking application configuration; inspect only opted-in package descriptors without building a host, resolving services, starting a
   server, or accessing the database. Propagate failures, including simultaneous operation and stream-disposal errors, through the existing command boundary.
3. Test publication to an isolated temporary directory containing an inert `.csproj` file fixture; don't run a standalone project or create a scratch test harness.
   Verify multiple files, missing/invalid UTF-8 resources, resource-read and disposal errors, invalid IDs including `.`, `..`, reserved Windows names and trailing
   dots, path traversal, static symlink/reparse-point rejection, existing-file skip, create-new races, and partial write/disposal failures. Verify no automatic deletion,
   a complete partial-output report, and both original and disposal errors. Test required/repeated/unknown options, help, host argument forwarding, configuration
   errors, provider `Register` failures, and absence of provider `Boot`, framework host build, server start, runner resolution, and database access. Verify package
   and application provider selection in both orders. Application configuration's own effects are outside this
   guarantee. Exercise copied source compilation using the existing Roslyn generator-driver infrastructure, then test native apply, no-op, and rollback selection
   against real SQLite with precompiled fixture declarations.
4. Test that registration alone never executes packaged migrations, publication before rebuild does not change history, and the rebuilt published declaration applies
   and rolls back through its own `Down`. Test a removed package with a retained published declaration, duplicate published declarations, version/ID mismatches,
   unrelated collisions, and F1 when an applied published declaration is removed even though the package remains registered. Cover package removal before first apply
   with no reservation, after apply with a matching reservation, and with a conflicting reservation. Test distinct origins claiming an existing reserved version.
   Verify a retained matching published declaration satisfies the guard
   for both coordinator rollback APIs. Test an assembly rename with the original explicit package ID and unchanged reservations and applied history. Validate that a
   failed match or collision occurs before application schema changes and does not alter existing reservations.
5. Add the Roslyn semantic analyzer described above under `Laravel.Generators/`, with generator-driver tests in `Laravel.Tests/`. Cover valid, malformed, duplicate
   local, and partially declared types, but retain runtime cross-assembly validation. Update `Laravel.Generators/README.md`, `Laravel.Generators/AGENTS.md`,
   `Laravel/README.md`, `Laravel.ExamplePackage/README.md`, and example app documentation with diagnostics, resource packaging, publish, rebuild, execution, and
   already-applied migration guidance.
6. Run `dotnet test Laravel.Tests/Laravel.Tests.csproj` and `dotnet build Laravel.sln --no-restore`; rerun native integration and owned discovery regression tests.

### Slice 5 — Verify operational paths and complete parity

Observable result: application migration declarations and provider/discovery setup no longer require FluentMigrator types, and commands, startup, and explicit
coordinator execution use the same wrapped migration set.

1. Verify Slice 1's directly replaced `WithDatabase` API and migrated controlled callers remain intact. Keep native FluentMigrator dependencies and meaningful native
   integration tests; do not expose a native configuration callback or claim Laravel PHP history compatibility.
2. Extend `Laravel.Tests/DatabaseCommandTests.cs` and `Laravel.Tests/MigrationCoordinationTests.cs` to exercise Laravel migrations through command apply/rollback,
   default-off and opted-in startup, explicit coordinator calls, acquisition failure, concurrent lease exclusion, loss/cancellation before and during execution,
   scoped disposal, and combined operation/cleanup failure. Assert provider boot precedes command and startup migration execution; a boot failure prevents runner
   resolution and migration execution and preserves host cleanup failures. Assert no web server starts in command mode and failure prevents startup. Successful apply and rollback
   paths must include published package and application migrations in the same numeric order and perform identity checks inside the held lease. Failure-before-run
   cases must verify that no migration executes.
3. Test a separately authored provider adapter using existing test dependencies: its public implementation contract exposes no FluentMigrator types; its internal
   setup registers one matching native processor and generator. Verify provider setup errors and multiple-provider rejection. Use MySQL and PostgreSQL dialect
   tests only as dialect evidence unless real services are available.
4. Complete the pinned-built-in mapping inventory and parity test; require no missing root, overload, stage, metadata, or exposed FluentMigrator type. Update
   `Laravel/README.md`, `Laravel/AGENTS.md`, `Laravel.ExampleApp/README.md`, root `README.md`, and `docs/standards/glossary.md` with conversion instructions,
   native numeric history behavior, provider adapter responsibilities, limitations, and recovery. Do not claim that an old `VersionInfo` table is migrated.
   Do not create ADRs or link durable docs to this plan.
5. Run `dotnet test Laravel.Tests/Laravel.Tests.csproj` and `dotnet build Laravel.sln --no-restore`. Verify the example migration command and rollback against an
   isolated SQLite database using the example's documented configuration; preserve the working tree and do not create a scratch application.

### Final engineering gates

1. Load `change-audit` with the `skill` tool after all slices pass. Audit every changed branch file for data-structure, state-representation, and control-flow
   simplifications; trace accepted edits, implement them, document evidence-backed skips, and rerun all affected tests.
2. Run the final fragility-audit verification: load `fragility-verify-changes` with the `skill` tool. Apply the change-scoped relevance gate, remediate each
   eligible proved finding in this execution, add and run focused failure tests, and re-verify until clean. Do not create or request another plan. Run
   `dotnet test Laravel.Tests/Laravel.Tests.csproj`, `dotnet build Laravel.sln --no-restore`, and `qlty smells --all`; compare Qlty with the resync baseline, confirm
   the assigned Slice 1 smell is removed, and fix new relevant smells.
3. After all sub-plans succeed, the agent running `plan-execute` deletes the `docs/_planning/laravel-owned-migration-api/` plan directory.
   Remove its `docs/_planning/_index.md` entry in the same change. Confirm deletion and follow `docs/_planning/README.md`.

## Configuration

No new environment keys or configuration files. `MigrationOptions` is startup-only code configuration: explicit migration assembly selection and at most one
`IMigrationProvider` with a nonempty connection string. Without explicit migration setup, the existing default SQLite registration uses the nonempty
`ConnectionStrings:DefaultConnection`; a supplied EF provider callback does not imply a migration provider. Settings are not hot-reloaded. Existing
`migrateOnStartup` remains false by default and existing optional lock configuration remains unchanged.

## Migration

FluentMigrator creates its native history under the configured `migrations` table name. The framework also creates durable migration identity metadata as described
above. This is a new framework with no existing applications or data to adopt, so no `VersionInfo` table migration or backfill is required.

## Tests

Use xUnit v3 in the existing `Laravel.Tests/` project with its SQLite and TestHost support. Run `dotnet test Laravel.Tests/Laravel.Tests.csproj` and
`dotnet build Laravel.sln --no-restore` for each slice. Use isolated SQLite databases and lightweight unit tests for pure mappings; use host-backed tests only for
command, startup, and lease boundaries. Reuse `Laravel.Tests/TestSupport/` helpers, including `ServiceRegistryCompilation` for Roslyn compilation; move existing
file-level helper methods in any changed test file to cohesive named test-support types. Keep and adapt existing meaningful tests; never skip tests, suppress
diagnostics, or use a formatter.

- **Slice 1:** public migration discovery, native `migrations` history, activation/disposal, SQLite round trip and rollback, duplicate/invalid metadata, provider and
  configuration failures, nonrelational EF registration, nonexecuting package registration, duplicate and historical identity conflicts, retained reservations,
  and fail-fast automatic-discovery stub.
- **Slice 2:** exhaustive schema-member mapping and no-type-leak checks, SQLite schema operations and reverse operations, invalid input, and provider-rejected
  operations. Test other provider dialects where installed without presenting dialect tests as live integration.
- **Slice 3:** exhaustive data, SQL/script, conditional, and inspection mapping; callback timing and failure; parameter safety; missing resource; transaction and
  history behavior; all built-in declaration forms, tags, traits, profiles, maintenance stages, forward-only failure, and automatic reversal.
- **Slice 4:** package source publishing, preflight and safe file creation, no framework-initiated server or database use, rebuild and published execution,
  already-applied history,
  package removal, duplicate/mismatched declarations, and Roslyn diagnostics.
- **Slice 5:** end-to-end command, startup, explicit coordinator, provider extension, lock, cancellation, disposal, and no-server/error reporting behavior; verify
  no application-facing migration or provider signature exposes FluentMigrator. Exercise package registration before and after database configuration.
- **Qlty:** the resync baseline reports a complex binary expression in `Laravel/Database/MigrationServiceCollectionExtensions.cs:57`. Slice 1 owns its removal and
  runs `qlty smells --all Laravel/Database/MigrationServiceCollectionExtensions.cs`. Run the final root scan and compare against this baseline.

## Documentation updates

Update `Laravel/README.md` and `Laravel/AGENTS.md` for the owned public migration and provider API, native implementation boundary, compatibility, and error/recovery
behavior. Update `Laravel.ExampleApp/README.md`, `Laravel.ExamplePackage/README.md`, `Laravel.Generators/README.md`, `Laravel.Generators/AGENTS.md`, root `README.md`, and
`docs/standards/glossary.md` for the new source contract. Show an explicit provider adapter, package registration, `migrate:publish`, rebuild, published execution,
and already-applied migration responsibilities. Show application database and migration selection in a Laravel service provider's `Register`, package migration and
source registration in the package provider's `Register`, and provider selection at the entry point. Explain that `Boot` runs after host build and isn't called by
`migrate:publish`. State that SQLite is the live-tested default; provider-specific
operations, transaction guarantees, and integration verification belong to each adapter/provider. Do not create ADR documents.
Explain assembly-derived package IDs, the single-assembly default, and how to retain the original ID with the explicit overload after an assembly rename; use the
same resolved ID for source registration, published attributes, and `migrate:publish`.
For a missing or conflicting identity, document how to stop migration writers, back up the database, inspect native applied versions and reservations, and compare
them with the deployed migration declarations. Restore the missing published declaration where possible; don't delete history or reservations to bypass a
conflict. Explain that manual reconciliation needs verified ownership and a database-specific recovery procedure before restarting migration writers.
The authorized correction to `docs/standards/policies/schema-migrations.md` is already present; verify it remains accurate.

## Plan validation

**Status:** Validated by plan-resync; workflow lenses and planning review are complete.

## Plan lifecycle

This plan is throwaway scaffolding, not durable documentation. Preserve the directory, master plan, and any sub-plans until all sub-plans succeed.
The agent running `plan-execute` deletes the `docs/_planning/laravel-owned-migration-api/` plan directory after every sub-plan succeeds.
Only that agent may delete it, when repository policy permits. Follow the lifecycle and file-operation confirmation rules.

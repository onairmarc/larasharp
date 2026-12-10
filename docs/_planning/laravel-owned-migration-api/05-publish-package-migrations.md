# Publish package migrations

## Dependencies

**Blocked by:** 04-support-declaration-forms.md

**Blocks:** 06-replace-native-configuration.md, 07-audit-changes.md

## Context

An explicitly selected package provider publishes source without a host or database; after rebuild and application assembly selection, the published declaration
runs under its package identity. Preserve native numeric history, durable identity reservations, coordinator and lease ownership, provider lifecycle, and the F1 guard.
Follow repository C# style, strong typing, native DI, structured logging, data access, thread safety, xUnit, and documentation rules. Do not run a formatter, skip
tests, suppress diagnostics, create analyzer release tracking, or create ADRs.

## Owned master-plan scope

Slice 4 steps 1–6; package source publication, published identities, analyzer contracts, F1 published-declaration regression, tests, and documentation.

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

Laravel service providers register package migration types and source descriptors in `Register`; `WithProvider<T>()` calls `Register` immediately. `Boot` occurs
only after host build. Application configuration selects package and application providers; package and application provider selection can occur in either order.
Installing a package alone does not register it. Existing package type registration is explicit and never executes package types. Default IDs derive from the common
assembly simple name, lowercase invariant without `.dll` or version; mixed assemblies fail. Explicit stable IDs permit multiple assemblies. Preserve the original
derived ID explicitly when renaming an assembly. IDs and migration IDs are 1–200 lowercase ASCII letters, digits, `-`, `_`, or `.`; `application` is reserved.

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

The entry point selects the provider with `WithProvider<ExamplePackageServiceProvider>()`; the application service provider selects its migration assembly.
The method bodies above are placeholders showing the API boundary, not a complete implementation.

Define `AddPackageMigrationSources(string packageId, params MigrationSource[] sources)` beside `AddPackageMigrations`. `MigrationSource` is a Laravel-owned record
containing numeric version, stable migration ID, resource assembly, and embedded resource name. Embed UTF-8 `.cs.txt` templates in the package assembly and exclude
them from `Compile`. Templates use a unique application-side namespace and class, retain `[MigrationVersion(version, migrationId)]`, and add
`[PublishedMigration(packageId)]`; copied source cannot collide with the package class full name. Identical source descriptors are idempotent; conflicting
identities, versions, resource names, or missing package migrations fail before files are written.

Add `migrate:publish --package <packageId> --project <projectDirectory>` through Spectre's typed `AddAsyncDelegate<PublishMigrationSettings>`, with required
package/project options. Reject missing, empty, repeated, and unknown options before application configuration; help succeeds without configuration. Pass host
arguments after application-level `--` unchanged. Invoke configuration and selected provider `Register` methods, then inspect package registration descriptors
on `NativeBuilder.Services` directly. Do not build a host, call provider `Boot`, resolve services or runner, map routes, start a server, acquire a migration lease,
or access the database. Application-supplied configuration owns its own effects.

Copy all package sources to `<projectDirectory>/Migrations/Packages/<packageId>/<version>_<migrationId>.cs`. Require an existing project directory with a
`.csproj`; reject missing packages or resources, invalid IDs, paths escaping the project, and existing symlink/reparse-point path components or targets. For
publication also reject `.`, `..`, trailing-dot components, and Windows reserved device names including extensions on every platform, without changing
registration identity. Normalize paths under the project, fully read resources, validate strict UTF-8 while preserving original bytes, and dispose input streams
before creating any output. Any preflight or resource failure creates no output files.

Skip and report existing regular files without overwriting; create missing files with create-new semantics. A create, write, flush, or dispose failure stops with a
nonzero result, preserves operation and disposal errors, and reports every file and directory created in this invocation, including incomplete files. Never delete
outputs automatically because another process could replace paths. The developer controls the project directory; static path checks are not a cross-platform sandbox
against concurrent replacement. Do not rewrite `.csproj`; default compile items disabled requires explicit inclusion.

Published declarations retain package ID, migration ID, and numeric version in native `migrations` history and `migration_identities`. On rebuild, selected application
assembly scanning finds `[PublishedMigration(packageId)]`; validate each published identity against registered package migrations and existing reservations, without
adding package types to the executable catalog. Reject duplicate published declarations, version/ID mismatches, and unrelated collisions before application schema
changes. A published declaration may remain after package removal; an unapplied version with no reservation is reserved normally, while an applied version with no
reservation fails. Source-resource registration is not required to discover already-published declarations. Publication never changes native history.

Reservations map a unique 64-bit version to non-null origin and migration ID strings of length 200. Compare identity ordinally, retain reservations after rollback,
and reject both version reuse and origin/ID reuse under another version. Native `migrations` is the sole applied-status source. Before inserting any reservation,
reject applied versions without matching reservations. Preserve existing single-runner or held-lease requirements.

Add `Laravel.Generators/MigrationDeclarationAnalyzer.cs` using existing Roslyn infrastructure: `LARAVEL003` for malformed migration IDs or invalid published
attributes; `LARAVEL004` for duplicate published identities in one compilation. Deduplicate partial symbols. Runtime registration, cross-assembly checks, and history
validation remain authoritative; do not imply cross-package analyzer visibility or automatic discovery. No runtime Roslyn dependency or analyzer release tracking.

## Failure behavior

F1 is high severity: native rollback intersects applied versions with discovered versions and can revert an older version when a newer applied declaration is
missing. The existing coordinator guard checks both rollback APIs under the lease and rejects the missing version without changing schema or history. Verify it
also rejects a removed applied published declaration even if the package remains registered; a restored matching declaration permits retry.

Configuration, resource, and file failures set `CommandApplication.Error`, return nonzero, and report once without secrets. Preserve simultaneous operation and
disposal errors and report partial outputs. Missing or conflicting identity reports the numeric version and validated origin/ID when available in static structured
logs without exception text, SQL, or connection strings. Preserve scoped operation and cleanup errors and hold the lease through disposal.

## Steps

1. Add the publication metadata, `[PublishedMigration]` attribute, and `AddPackageMigrationSources` registration under `Laravel/Database/`. In
   `Laravel.ExamplePackage/ExamplePackageServiceProvider.cs`, register the package migrations and sources in `Register`, preserving its existing services and routes.
   Define a package-side example resource with the same stable identity as its packaged declaration and a distinct application-side type name. Update the loader to
   include the published declaration, enforce exact origin/version/ID matching, and allow the published declaration to remain after package removal.
2. Add `migrate:publish` to `Laravel/CommandApplication.cs` and implement source copying under `Laravel/Database/` using the publication contract above. Parse and
   validate options before invoking application configuration; inspect only opted-in package descriptors without building a host, resolving services, starting a
   server, or accessing the database. Propagate failures, including simultaneous operation and stream-disposal errors, through the existing command boundary.
3. Test publication to an isolated temporary directory containing an inert `.csproj` file fixture; don't run a standalone project or create a scratch test harness.
   Verify multiple files, missing/invalid UTF-8 resources, resource-read and disposal errors, invalid IDs including `.`, `..`, reserved Windows names and trailing
   dots, path traversal, static symlink/reparse-point rejection, existing-file skip, create-new races, and partial write/disposal failures. Verify no automatic deletion,
   a complete partial-output report, and both original and disposal errors. Test required/repeated/unknown options, help, host argument forwarding, configuration
   errors, provider `Register` failures, and absence of provider `Boot`, framework host build, server start, runner resolution, and database access. Verify package
   and application provider selection in both orders. Application configuration's own effects are outside this guarantee. Exercise copied source compilation using the
   existing Roslyn generator-driver infrastructure, then test native apply, no-op, and rollback selection against real SQLite with precompiled fixture declarations.
4. Test that registration alone never executes packaged migrations, publication before rebuild does not change history, and the rebuilt published declaration applies
   and rolls back through its own `Down`. Test a removed package with a retained published declaration, duplicate published declarations, version/ID mismatches,
   unrelated collisions, and F1 when an applied published declaration is removed even though the package remains registered. Cover package removal before first apply
   with no reservation, after apply with a matching reservation, and with a conflicting reservation. Test distinct origins claiming an existing reserved version.
   Verify a retained matching published declaration satisfies the guard for both coordinator rollback APIs. Test an assembly rename with the original explicit package
   ID and unchanged reservations and applied history. Validate that a failed match or collision occurs before application schema changes and does not alter existing
   reservations.
5. Add the Roslyn semantic analyzer described above under `Laravel.Generators/`, with generator-driver tests in `Laravel.Tests/`. Cover valid, malformed, duplicate
   local, and partially declared types, but retain runtime cross-assembly validation. Update `Laravel.Generators/README.md`, `Laravel.Generators/AGENTS.md`,
   `Laravel/README.md`, `Laravel.ExamplePackage/README.md`, and example app documentation with diagnostics, resource packaging, publish, rebuild, execution, and
   already-applied migration guidance.
6. Run `dotnet test Laravel.Tests/Laravel.Tests.csproj` and `dotnet build Laravel.sln --no-restore`; rerun native integration and owned discovery regression tests.

## Verification

Run `dotnet test Laravel.Tests/Laravel.Tests.csproj` and `dotnet build Laravel.sln --no-restore`; rerun native integration and owned discovery regression tests.
Use existing xUnit v3 fixtures and test support. The baseline smell in package registration belongs to Slice 1; none is assigned to this slice.

## Documentation

Update `Laravel.Generators/README.md`, `Laravel.Generators/AGENTS.md`, `Laravel/README.md`, `Laravel.ExamplePackage/README.md`, and
`Laravel.ExampleApp/README.md` with diagnostics, resource packaging, provider `Register`, publish, rebuild, explicit compile inclusion, execution, and already-applied
migration responsibilities. Explain `Boot` is not called by publication, package ID derivation and assembly-rename preservation, partial-output inspection and manual
removal before retry, and no automatic cleanup. Developers must not alter applied effects; add a migration and verify published `Down` against deployed schema.
Document stopping writers, backup, inspection and restoration of missing declarations, and verified database-specific reconciliation without deleting history or
reservations to bypass conflicts.

## Acceptance Criteria

- Publishing, rebuilding, applying, and rolling back a package declaration works with stable origin and native history; package types never execute.
- All publication, provider-lifecycle, analyzer, identity, F1, partial-failure, and recovery cases above pass, as do the test project and required build.

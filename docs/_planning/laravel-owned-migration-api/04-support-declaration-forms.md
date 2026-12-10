# Support migration declaration forms

## Dependencies

**Blocked by:** 03-support-data-operations.md

**Blocks:** 05-publish-package-migrations.md, 07-audit-changes.md

## Context

Application authors can use the pinned native declaration forms through Laravel-owned types and native runner semantics. Maintain native hosting, scoped DI,
coordinator leases, C# naming, strong typing, thread safety, structured logging, and repository testing policies. Tests use xUnit v3 in `Laravel.Tests/` and existing
test support; move file-level helpers in changed test files to cohesive named support types. Do not run formatters, skip tests, suppress diagnostics, or create ADRs.

## Owned master-plan scope

Slice 3 step 4 and declaration-form contracts in Migration declarations and versioned discovery, Full pinned migration operations, Tests, and Documentation updates.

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

Provide Laravel-owned equivalents for pinned FluentMigrator 8.0.1 built-in timestamped versions, tags and tag behavior, traits, auto-reversing, forward-only,
automatic embedded-script migrations, maintenance stages, and profiles. Translate options and filtering into native runner semantics without another execution engine.
Forward-only rollback fails explicitly as the native form does. Automatic reversal delegates to native expression reversal and propagates irreversible-expression
errors. Preserve the original migration type and assembly where native naming and embedded-script lookup require them. The authorized application-policy correction
does not restrict framework capabilities.

Bridge maintenance and profile declarations via internal `LaravelMaintenanceLoader` and `LaravelProfileLoader`, implementations of native loader interfaces, not
the versioned migration loader. The maintenance loader returns native metadata for the requested stage; the profile loader applies selected profiles via the native
runner. Both resolve declarations in the runner scope and preserve configured filters and selection semantics. Preserve native ordering, tags, profiles, and
transaction behavior. No public migration API exposes FluentMigrator types.

## Failure behavior

Propagate activation, native reverse, forward-only rollback, resource lookup, generator, and cleanup errors without false success history. Preserve transaction and
partial-effect semantics and hold the coordinator lease through scope disposal. Report failures once at command/startup boundaries without SQL, credentials, or
exception text.

## Steps

1. Implement Laravel-owned timestamped versions, tags, traits, auto-reversing, forward-only, automatic script, maintenance, and profile declarations. Bridge
   maintenance and profile discovery through their native loaders rather than treating them as versioned migrations; preserve native ordering, tags, profiles, and
   transaction behavior. Add tests for version calculations, filtering, trait lookup, maintenance stages, profile execution, native reverse failure, forward-only
   rollback failure, and resource lookup from the original migration type. Rerun native integration and owned discovery regression tests, the test project, and build.
2. Extend the existing pinned-member mapping inventory and no-native-type-leak checks for these declarations, and update the library README.

## Verification

Run `dotnet test Laravel.Tests/Laravel.Tests.csproj` and `dotnet build Laravel.sln --no-restore`. Use existing fixtures and isolated SQLite databases. The baseline
smell in package registration belongs to Slice 1; none is assigned to this slice.

## Documentation

Update `Laravel/README.md` with declaration examples, tag and profile selection, native reversal limitations, forward-only rollback failure, and original-assembly
resource lookup.

## Acceptance Criteria

- All listed declaration forms execute through the correct native runner loaders with filtering and metadata preserved.
- Focused failure tests, native integration and owned discovery regression tests, the test project, and the required build pass.

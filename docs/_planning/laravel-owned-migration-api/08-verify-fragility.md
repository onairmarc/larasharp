# Verify migration failure paths

## Dependencies

**Blocked by:** 07-audit-changes.md

**Blocks:** none

## Context

Verify the completed Laravel-owned migration API, provider configuration, and package publication preserve native FluentMigrator 8.0.1 execution, numeric
`migrations` history, ordering, rollback, SQL generation, and transactions. Application and package providers register migrations in `Register`; package publication
does not build or boot a host. Durable `migration_identities` prevent historical ownership collisions. The coordinator holds its optional lease across execution and
scope cleanup. No public migration/provider signature exposes FluentMigrator types.

F1: native rollback intersects applied and discovered versions, so a removed newer applied declaration can make rollback revert an older one. The coordinator must
reject missing applied versions under its held lease for both rollback APIs, preserve schema and history, identify the version, and permit retry after restoration.
Provider, discovery, activation, adapter, reservation, generator, SQL, and cleanup errors must propagate without false success; preserve operation and disposal
errors and report safely once. Cancellation and lease loss do not interrupt an in-progress synchronous migration.

Follow repository C# style, native hosting and DI, structured logging, thread safety, xUnit, no formatter, no suppression, and no skipped-test policies.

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

## Steps

1. After change-audit, load `fragility-verify-changes` with the `skill` tool over every branch change and directly affected call path. Supply the outcome and
   acceptance criteria in this document, implemented changes, and relevant call paths. Apply the change-scoped relevance gate: an eligible proved issue is introduced
   or worsened by the change, blocks an acceptance criterion, or must be fixed for safe implementation.
2. Confirm F1 and all other remediated findings have their required behavior and focused failure-path tests; simplified flows handle proved errors; change-audit
   introduced no proved fragile path; and no eligible proved failure remains. Remediate each eligible finding in this execution, add and run focused tests, and
   repeat verification until clean. Do not create or request another plan. Stop before plan deletion only if remediation needs a user decision.
3. Run `dotnet test Laravel.Tests/Laravel.Tests.csproj`, `dotnet build Laravel.sln --no-restore`, and `qlty smells --all` from the repository root. The baseline
   includes the complex binary expression in `Laravel/Database/MigrationServiceCollectionExtensions.cs:57`, assigned to Slice 1. Confirm its removal, compare results,
   and fix new relevant smells. Re-verify until clean. Do not create or request another plan.

## Verification

Focused failure-path tests and the required xUnit suite, static-analysis build, final Qlty scan, and repeat fragility verification must pass. The agent running
`plan-execute`, not this sub-plan agent, deletes `docs/_planning/laravel-owned-migration-api/` only after every sub-plan succeeds and repository policy permits it,
then removes its `docs/_planning/_index.md` entry in the same change and follows `docs/_planning/README.md`.

## Acceptance Criteria

- F1 and other eligible proved failure paths have the required handling and focused regression proof; no eligible proved finding remains.
- The test project, required build, and final Qlty comparison pass, and the plan directory is retained until the orchestrator is authorized to remove it.

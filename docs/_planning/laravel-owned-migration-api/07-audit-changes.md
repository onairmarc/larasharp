# Audit changed files

## Dependencies

**Blocked by:** 01-run-owned-migrations.md, 02-support-schema-operations.md, 03-support-data-operations.md, 04-support-declaration-forms.md, 05-publish-package-migrations.md, 06-replace-native-configuration.md

**Blocks:** 08-verify-fragility.md

## Context

All behavioral slices and their tests must pass before this terminal gate. Audit every file changed on the branch for materially useful simplifications while
preserving the Laravel-owned migration API, FluentMigrator execution and numeric history, migration identities, provider lifecycle, coordinator lease, and failures.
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

1. Load `change-audit` with the `skill` tool after all slices pass. Audit every changed branch file for data-structure, state-representation, and control-flow
   simplifications; trace accepted edits, implement them, document evidence-backed skips, and rerun all affected tests.
2. Account for each file and do not require speculative recursive tracing solely to justify a no-finding review.

## Verification

Run the affected xUnit suite with `dotnet test Laravel.Tests/Laravel.Tests.csproj` and static analysis with `dotnet build Laravel.sln --no-restore`.

## Acceptance Criteria

- Every changed branch file is accounted for, accepted simplifications are implemented, evidence-backed skips are recorded, and affected tests and build pass.

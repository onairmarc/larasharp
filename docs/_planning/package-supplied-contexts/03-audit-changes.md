# Audit branch changes

## Dependencies

**Blocked by:** 01-register-package-contexts.md, 02-ship-package-migrations.md

**Blocks:** 04-verify-fragility.md

## Context

After both behavioral slices and their tests pass, audit every file changed on the branch for materially useful data-structure, state-representation, and
control-flow simplifications. Account for each changed file; allow an evidence-backed skip when no material candidate exists. Trace the full impact of accepted
edits rather than requiring speculative recursive tracing to justify a no-finding review. Preserve the package-context registration, isolated histories,
package-owned migrations, provider behavior, documentation, and failure contracts.

Apply the repository's C# style, structured logging, thread-safety, testing, dependency-license, and error-handling policies. Do not suppress diagnostics or
skip tests. CI owns formatting; never run a formatter or style linter.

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

1. After all behavioral slices and tests pass, load `change-audit` with the `skill` tool; account for every changed branch file, implement accepted data-structure,
   state-representation, and control-flow simplifications, and rerun focused tests plus the required build and full test suite.
2. Preserve evidence-backed skips for changed files with no material simplification. Trace all callers and effects for each accepted edit; do not add speculative
   tracing just to justify a no-finding review.

## Verification

Run affected scoped xUnit v3 tests in `Laravel.Tests/`, `dotnet build Laravel.sln --no-restore`, and
`dotnet test Laravel.Tests/Laravel.Tests.csproj` after accepted fixes, with a disposable MySQL 8 service and `LARAVEL_TEST_MYSQL` configured.

## Acceptance Criteria

- Every changed branch file is accounted for with an accepted simplification or an evidence-backed skip; accepted fixes preserve observable behavior.
- Focused tests, the solution build, and the full test project pass. Plan files remain in place for the final verification gate.

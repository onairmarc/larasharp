# Verify fragility and final gates

## Dependencies

**Blocked by:** 03-audit-changes.md

**Blocks:** none

## Context

Verify the completed package-supplied-context feature and every branch change after change-audit. The required outcome is explicit package selection, a
package-owned EF context against the host database, one package-authored migration sequence for SQLite and Pomelo MySQL, package-assembly discovery, isolated
stable histories, runtime/design-time parity, and explicit EF execution without startup migrations or copied host migration files.

Check both acceptance-blocking chains: **F1**, `WithDatabase` rejects a second context and provider registration can poison the builder; package registration
must coexist with the host without weakening that rejection. **F2**, a shared EF history can mark a same-ID independent migration as already applied; distinct
histories must let both operations run. Verify registration order, callback and provider failures, no package DDL before validation, options and model isolation,
resource ownership and cleanup, native EF tooling, fresh and repeated migrations, populated upgrades, SQLite rebuilds and rollback, real-provider identity and
types, and enabled drift validation. Preserve the accepted native EF limit: synchronous context disposal can mask a simultaneous EF operation failure.

Project rules: use native EF and ASP.NET Core, preserve structured logging and existing error boundaries, protect shared mutable state, use xUnit v3, respect
dependency licensing, and fix failures without suppressions or skipped tests. CI owns formatting; never run a formatter or style linter. Durable documentation
must already ship with the two behavioral slices; don't create ADRs.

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

1. For the final fragility-audit verification, load `fragility-verify-changes` with the `skill` tool after `change-audit`; verify F1, F2, all changed paths, cleanup,
   and failure behavior. Remediate each
   eligible proved finding in this same verification step, add focused tests, and repeat until clean; do not create another plan. Run `qlty smells --all` from the
   repository root, compare against the baseline, and fix new smells in changed code.
2. Supply the outcome, acceptance criteria, implemented changes, and relevant call paths above. Apply change relevance: inspecting a caller alone does not make
   unrelated pre-existing failures eligible. Run affected suites after fixes. Stop before plan deletion only when remediation needs a user decision.
3. The Qlty baseline contained complexity 18 in
   `Laravel.Generators/ModelRegistryGenerator.cs:Emit`, outside planned affected code; no baseline smell was assigned.
4. Run focused tests, `dotnet build Laravel.sln --no-restore`, and `dotnet test Laravel.Tests/Laravel.Tests.csproj` with disposable MySQL 8 and
   `LARAVEL_TEST_MYSQL` configured. Confirm durable documentation and the plan index reflect the completed work.
5. Only after every sub-plan succeeds, the agent running `plan-execute` deletes the `docs/_planning/package-supplied-contexts/` directory and updates
   `docs/_planning/_index.md` in the same change, following the repository lifecycle and file-deletion approval rules. This sub-plan's agent does not delete it.

## Verification

Use the existing xUnit v3 tests in `Laravel.Tests/`, native EF tooling, SQLite and disposable real MySQL patterns. Rerun focused tests and re-verify after every
accepted fragility fix, followed by the required solution build, full test project, and repository-wide Qlty scan.

## Acceptance Criteria

- F1, F2, all changed paths, cleanup, and failure behavior have focused proof; no eligible proved finding remains after remediation and re-verification.
- The focused tests, required build, full test project, and final Qlty comparison pass without new changed-code smells or suppressions.
- Durable documentation is present and accurate. Plan artifacts remain in place until the `plan-execute` agent performs authorized cleanup.

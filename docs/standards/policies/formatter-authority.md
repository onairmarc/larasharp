# Formatter authority

CI owns formatting and style linting. A coding agent must never run a formatter or style linter, including in check or dry-run mode.

A single formatting authority prevents competing rewrites and keeps formatting changes separate from behavioral work.

**Rules:**

- Only CI may run `dotnet format LaraSharp.sln` or any other formatter, style linter, import sorter, or codemod. Developers must never run these tools locally.
  Agents must never run them in any mode, including check and dry-run modes.
- Do not hand-match formatter output or act on style-only findings; leave formatting to CI.
- A missing formatting step in the [CI workflow](../../../.github/workflows/ci-framework.yml) grants no local exception. The solution build checks compiler and
  analyzer diagnostics. It does not certify formatting.
- Keep each repository-wide formatting sweep on its own branch, in a separate commit produced by CI.
- `dotnet build LaraSharp.sln --no-restore` is a separate static-analysis command and is required; see [static analysis](./static-analysis.md).

**Example:** Run the required build to check compiler and analyzer findings, but do not run `dotnet format`, even with a verification flag.

> Severity for plan review: **BLOCK**.

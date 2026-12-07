# Formatter authority

CI owns formatting and style linting. A coding agent must never run a formatter or style linter, including in check or dry-run mode.

A single formatting authority prevents competing rewrites and keeps formatting changes separate from behavioral work.

**Rules:**

- Do not run `dotnet format Laravel.sln`, any formatter, style linter, import sorter, or codemod in any mode, including check and dry-run modes.
- Do not hand-match formatter output or act on style-only findings; leave formatting to CI.
- Do not run whole-repository formatting as part of unrelated work.
- `dotnet build Laravel.sln --no-restore` is a separate static-analysis command and is required; see [static analysis](./static-analysis.md).

**Example:** Run the required build to check compiler and analyzer findings, but do not run `dotnet format`, even with a verification flag.

> Severity for plan review: **BLOCK**.

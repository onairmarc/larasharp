# Version control

Use focused commits that explain why a change was needed.

A focused history makes review and later investigation easier.

**Rules:**

- Do not commit directly to `main`; use a branch and pull request.
- Keep unrelated concerns and formatting sweeps out of behavioral commits.
- Explain the reason for a change in its commit message.
- Do not commit build output, caches, credentials, or local environment files. Track only explicitly approved generated artifacts.
- Follow the [contribution gate](../../../src/LaraSharp.Tools/README.md) for issue links and branch targets. The documentation exemption depends on file paths. A
  module README under `src/` or a page under `site/` falls outside `docs/` and `lang/`. For renames, check both paths.
- Keep project moves together with the solution, build references, workflow path filters, and documentation that use those paths.
- [Qlty CI](../../../.github/workflows/ci-qlty.yml) checks every non-draft pull request, including documentation-only changes. Marking a draft ready for review
  starts the check. CI never applies fixes. Merging into `main` requires Qlty to exit successfully and end its report with `✔ No issues`.
- On non-draft pull requests and pushes to `main`, [framework CI](../../../.github/workflows/ci-framework.yml) builds the solution and runs the framework tests
  for changes to the framework, analyzers, generators, examples, framework tests, solution, or shared build settings.
- [Tooling CI](../../../.github/workflows/ci-tools.yml) runs on those events for changes under `src/LaraSharp.Tools/` or `tests/LaraSharp.Tools.Tests/`. Both
  workflows ignore Markdown files and `docs/` directories. A diff that matches both workflows runs both suites.

**Example:** Explain the failure a route-registration change prevents rather than repeating the changed method name.

> Severity for plan review: **WARN**.

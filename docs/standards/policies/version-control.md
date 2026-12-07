# Version control

Use focused commits that explain why a change was needed.

A focused history makes review and later investigation easier.

**Rules:**

- Do not commit directly to `main`; use a branch and pull request.
- Keep unrelated concerns and formatting sweeps out of behavioral commits.
- Explain the reason for a change in its commit message.
- Do not commit build output, caches, credentials, or local environment files. Track dependency lockfiles and only explicitly approved generated artifacts.

**Example:** Explain the failure a route-registration change prevents rather than repeating the changed method name.

> Severity for plan review: **WARN**.

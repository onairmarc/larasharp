# Code style

Write clear C# that matches surrounding code and leave automated formatting to CI.

One formatting authority avoids unrelated changes and inconsistent formatting across contributors.

**Rules:**

- Use the root [`.editorconfig`](../../../.editorconfig). Do not add per-module or per-directory style overrides.
- Only CI runs `dotnet format LaraSharp.sln`. Developers and agents must never run formatters or style linters locally in any mode.
  See [formatter authority](./formatter-authority.md).
- Run the separate required analyzer command described in [static analysis](./static-analysis.md).
- Match nearby naming, structure, comment density, and idiom. Favor clear control flow and descriptive names.
- Do not make unrelated whitespace-only changes to anticipate formatter output.

**Example:** Express a route registration with a clear guard and return value rather than compressing multiple operations onto one line.

> Severity for plan review: **BLOCK**.

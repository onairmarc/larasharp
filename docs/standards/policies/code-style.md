# Code style

Write clear C# that matches surrounding code and leave automated formatting to CI.

One formatting authority avoids unrelated changes and inconsistent formatting across contributors.

**Rules:**

- Use project-level formatting settings rather than per-directory overrides.
- Agents must not run `dotnet format Laravel.sln` or any style formatter in any mode; see [formatter authority](./formatter-authority.md).
- Run the separate required analyzer command described in [static analysis](./static-analysis.md).
- Match nearby naming, structure, and idiom; favor clear control flow and descriptive names.
- Do not make unrelated whitespace-only changes to anticipate formatter output.

**Example:** Express a route registration with a clear guard and return value rather than compressing multiple operations onto one line.

> Severity for plan review: **BLOCK**.

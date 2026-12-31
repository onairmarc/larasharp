# Code style

Write clear C# that matches surrounding code and leave automated formatting to CI.

One formatting authority avoids unrelated changes and inconsistent formatting across contributors.

**Rules:**

- Use the root [`.editorconfig`](../../../.editorconfig). Do not add per-module or per-directory style overrides.
- Only CI runs `dotnet format LaraSharp.sln`. Developers and agents must never run formatters or style linters locally in any mode. See
  [formatter authority](./formatter-authority.md).
- Run the separate required analyzer command described in [static analysis](./static-analysis.md).
- Use LINQ method syntax. The [repository analyzer](../../../src/LaraSharp.Analyzers/README.md#linq-diagnostic) reports `LARAVEL003` for query syntax.
- Match nearby naming, structure, comment density, and idiom. Favor clear control flow and descriptive names.
- Do not make unrelated whitespace-only changes to anticipate formatter output.

**Example:** Write `orders.Where(order => order.IsOpen)` to select open orders. Keep a registration guard and its return value on separate lines when combining
them would obscure control flow.

> Severity for plan review: **BLOCK**.

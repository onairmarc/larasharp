# xUnit theories

Use an xUnit theory with one visible data row per scenario when cases share the same behavioral contract.

A theory keeps shared setup and assertions together while showing each scenario separately.

**Rules:**

- Prefer `[Theory]` when cases share setup, invocation, cleanup, and assertion shape. A one-row theory is valid for a naturally data-driven contract when you can
  add another row without changing the test body.
- Use `[InlineData]` for attribute-supported values and `[MemberData]` for complex values or generated rows.
- Preserve each converted fact as a separately visible data row.
- Keep `[Fact]` or the existing specialized test attribute when fixture state, asynchronous sequencing, cancellation, test collection, timeout, resource lifetime,
  platform requirements, or asserted behavior differs.
- Keep existing shared builders and fixtures; do not add a helper solely to package theory data.
- Tests live in `tests/LaraSharp.Tests/` and run with `dotnet test tests/LaraSharp.Tests/LaraSharp.Tests.csproj`. See [technology stack](../technology-stack.md) for the xUnit
  version.

**Example:** In `tests/LaraSharp.Tests/Routing/MvcRouteTests.cs`, `Router_ReplacementToken_UsesNativePatternValidation` uses `[InlineData("/[controller]")]` and
`[InlineData("/[action]")]`. Each row runs the same `Assert.NotNull` checks for route registration and naming.

> Severity for plan review: **BLOCK**.

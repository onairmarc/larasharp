# xUnit theories

Use an xUnit theory with one visible data row per scenario when cases share the same behavioral contract.

A theory keeps shared setup and assertions together while showing each scenario separately.

**Rules:**

- Prefer `[Theory]` when cases share setup, invocation, cleanup, and assertion shape. A one-row theory is valid for a naturally data-driven contract.
- Use `[InlineData]` for attribute-supported values and `MemberData` for complex values.
- Preserve each converted fact as a separately visible data row.
- Keep `[Fact]` when fixture state, asynchronous sequencing, cancellation, lifetime, platform, or asserted behavior differs.
- Keep existing shared builders and fixtures; do not add a helper solely to package theory data.
- Tests live in `Laravel.Tests/` and run with `dotnet test Laravel.Tests/Laravel.Tests.csproj`. See [technology stack](../technology-stack.md) for the xUnit
  version.

**Example:** Use `[InlineData("/", true)]` and `[InlineData("", false)]` on the same theory when each row exercises the same path-validation contract.

> Severity for plan review: **BLOCK**.

# Testing

Cover behavioral changes with xUnit tests that assert the public contract rather than incidental implementation details.

Behavior-focused tests survive harmless refactoring while revealing regressions. A failing reproduction proves a bug fix addresses the reported behavior.

**Rules:**

- Add coverage for each behavioral change. Start a bug fix with a failing reproduction.
- Run `dotnet test tests/LaraSharp.Tests/LaraSharp.Tests.csproj` and resolve failures before merging.
- Follow xUnit conventions and use data-driven tests when the cases share a contract; see [xUnit theories](./xunit-theories.md).
- Keep separate tests when setup, sequencing, fixture state, cleanup, cancellation, or assertions differ.
- Never skip, mark pending, or delete a failing test to reach green. Fix code or correct an expectation with a reason.
- Cover one behavior per test. Use assertions that identify the broken contract without relying on incidental wording. Fix any failing tests encountered.
- Keep setup economical; follow [test suite performance](./test-suite-performance.md).
- Place framework, analyzer, and generator tests in `tests/LaraSharp.Tests/`, with `*Tests.cs` files and `Method_Condition_Expected` test names.
  GitHub tooling has a separate suite: `dotnet test tests/LaraSharp.Tools.Tests/LaraSharp.Tools.Tests.csproj`.

**Example:** Assert that registering the same route definition twice throws, rather than depending on the exact wording of the exception message.

> Severity for plan review: **BLOCK**.

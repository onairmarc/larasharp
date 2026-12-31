# Testing

Cover behavioral changes with xUnit tests that assert the public contract rather than incidental implementation details.

Behavior-focused tests survive harmless refactoring while revealing regressions. A failing reproduction proves a bug fix addresses the reported behavior.

**Rules:**

- Add coverage for each behavioral change. Start a bug fix with a failing reproduction.
- Run `dotnet test tests/LaraSharp.Tests/LaraSharp.Tests.csproj` before merging. Start Docker or set `LARAVEL_TEST_MYSQL` to a disposable MySQL server's
  connection string. For GitHub tooling changes, also run `dotnet test tests/LaraSharp.Tools.Tests/LaraSharp.Tools.Tests.csproj`.
- Follow xUnit conventions and use data-driven tests when the cases share a contract; see [xUnit theories](./xunit-theories.md).
- Keep separate tests when setup, sequencing, fixture state, cleanup, cancellation, platform requirements, or assertions differ.
- Never skip, mark pending, or delete a failing test to reach green. Fix code or correct an expectation with a reason.
- Cover one behavior per test. Use assertions that identify the broken contract without relying on incidental wording. Fix any failing tests encountered.
- Keep setup economical; follow [test suite performance](./test-suite-performance.md).
- Put framework, analyzer, generator, and example integration tests in `tests/LaraSharp.Tests/`. Put tests for `src/LaraSharp.Tools/` and GitHub workflows in
  `tests/LaraSharp.Tools.Tests/`. Use `*Tests.cs` files and `Method_Condition_Expected` test names in both projects.
- To run one class, append `--filter FullyQualifiedName~MvcRouteTests` to the framework command or `--filter FullyQualifiedName~GitHubIssueAssignmentTests` to the
  tooling command. Resolve all failures before merging.

**Example:** For an ignored assignment event, `Assert.Empty(server.Requests);` verifies that the tool made no GitHub calls. Matching console output alone could
miss an unexpected request.

> Severity for plan review: **BLOCK**.

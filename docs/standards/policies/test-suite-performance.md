# Test suite performance

Use the lightest test harness that exercises the behavior and avoid repeating expensive setup.

Unnecessary host startup and duplicate fixtures multiply test time across every run and worker.

**Rules:**

- Keep pure logic tests in plain xUnit classes outside expensive fixtures. Start an ASP.NET Core test host only when the behavior needs it.
- For MySQL integration tests, reuse `IClassFixture<MySqlTestServer>` for server setup. Call `MySqlTestDatabase.RunAsync(server, ...)` to create an isolated
  database for the callback and drop it afterward. See [test helper classes](./test-helper-classes.md).
- Reuse existing shared setup and fakes rather than adding duplicate ones.
- Keep each test discoverable by the `LaraSharp.Tests` project.
- Consolidate near-identical host-backed cases into a theory when every assertion and scenario remains visible; see [xUnit theories](./xunit-theories.md).
- Preserve test isolation and do not clear resources shared by parallel workers.

**Example:** Exercise a pure route-definition validation rule directly rather than starting an HTTP host for every input.

> Severity for plan review: **BLOCK**.

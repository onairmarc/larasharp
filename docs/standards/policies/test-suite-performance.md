# Test suite performance

Use the lightest test harness that exercises the behavior and avoid repeating expensive setup.

Unnecessary host startup and duplicate fixtures multiply test time across every run and worker.

**Rules:**

- Keep pure logic tests in plain xUnit classes outside expensive fixtures. Start an ASP.NET Core test host only when the behavior needs it.
- For MySQL integration tests, reuse `IClassFixture<MySqlTestServer>` for server setup. Call `MySqlTestDatabase.RunAsync(server, ...)` to create an isolated
  database for the callback and drop it afterward. See [test helper classes](./test-helper-classes.md).
- For tests that run `src/LaraSharp.Tools/`, use `[Collection("GitHub tool")]` and inject `GitHubToolFixture`. The fixture builds the tool once per collection.
  Keep each test's loopback responses and request history isolated.
- Reuse existing shared setup and fakes. When only the number of calls matters, record calls without persisting a row for each one.
- Build only the data each test needs. Follow [test data factories](./test-data-factories.md) for lazy defaults and parent reuse. For count or shape checks
  that need 50 or more persisted rows, use bounded batches unless the test exercises per-row saves.
- Verify that xUnit discovers each test in `tests/LaraSharp.Tests/` or `tests/LaraSharp.Tools.Tests/`. Append `--list-tests` to the relevant
  [test command](./testing.md) to check discovery.
- Consolidate near-identical host-backed cases into a theory when every assertion and scenario remains visible; see [xUnit theories](./xunit-theories.md).
- Preserve test isolation and do not clear resources shared by parallel workers.

**Example:** To seed `MySqlWidget` rows for a count check, call `context.AddRange(batch)` and `await context.SaveChangesAsync(token)` once per batch.
Use a separate setup context per batch to bound the number of tracked entities. EF Core may issue multiple SQL statements per save.

> Severity for plan review: **BLOCK**.

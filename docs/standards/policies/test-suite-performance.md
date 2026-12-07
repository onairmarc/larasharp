# Test suite performance

Use the lightest test harness that exercises the behavior and avoid repeating expensive setup.

Unnecessary host startup and duplicate fixtures multiply test time across every run and worker.

**Rules:**

- Use plain xUnit tests for pure logic; start an ASP.NET Core test host only when the behavior needs it.
- Reuse existing shared setup and fakes rather than adding duplicate ones.
- Keep each test discoverable by the `Laravel.Tests` project.
- Consolidate near-identical host-backed cases into a theory when every assertion and scenario remains visible; see [xUnit theories](./xunit-theories.md).
- Preserve test isolation and do not clear resources shared by parallel workers.

**Example:** Exercise a pure route-definition validation rule directly rather than starting an HTTP host for every input.

> Severity for plan review: **BLOCK**.

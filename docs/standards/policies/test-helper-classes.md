# Test helper classes

Put shared test logic in named, importable helper types rather than free-floating helpers in test files.

Named types make ownership and callers visible. Test data construction remains the responsibility of [test data factories](./test-data-factories.md).

**Rules:**

- Keep framework helpers in `tests/LaraSharp.Tests/TestSupport/`. Import them with `using LaraSharp.Tests.TestSupport;`.
- Keep GitHub tooling helpers in `tests/LaraSharp.Tools.Tests/TestSupport/`. Import them with `using LaraSharp.Tools.Tests.TestSupport;`.
- Name each helper type in PascalCase for one concern. Qualify static calls with the type name and avoid catch-all helper types.
- Do not declare new file-level or nested helper functions in test files.
- Move existing file-level helpers to a helper type when changing their file.
- A helper can compose a multi-entity scenario, but must not wrap or re-default a single entity's factory.

**Example:** Call `ServiceRegistryCompilation.Generate(source)` instead of copying a local `Generate` function into each generator test file. For GitHub API
tests, call `GitHubLoopbackServer.StartAsync` to start a server with the test's response handler.

> Severity for plan review: **BLOCK**.

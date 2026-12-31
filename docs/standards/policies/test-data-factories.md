# Test data factories

Use shared factories or builders with named states for recurring test entities.

A shared factory keeps valid defaults and variations together instead of duplicating object assembly throughout tests.

**Rules:**

- Give recurring test entities a shared C# factory or builder in the owning test project's `TestSupport/` directory. Use named methods for meaningful states.
- Prefer named states to bags of overrides; keep relationship setup in the factory unless the relationship is under test.
- Resolve defaults lazily. When the test supplies a parent or foreign key, skip the default lookup and creation. Keep in-memory builders free of database writes.
- For persisted data, reuse a compatible parent from the current test database before creating one. Respect uniqueness and distinct-key constraints. Never cache
  row IDs across tests. `MySqlTestDatabase.RunAsync` drops its database after each callback.
- Do not add per-file builders or wrap a single factory in a helper. Shared test logic follows [test helper classes](./test-helper-classes.md).
- Assert values set explicitly by the test, not incidental factory defaults.

**Example:** If several tests need a `MySqlWidget` with zero quantity, give the shared builder an `OutOfStock()` state that sets `Quantity` to `0`. A test that
checks the widget's name should supply that name explicitly.

> Severity for plan review: **BLOCK**.

# Test helper classes

Put shared test logic in named, importable helper types rather than free-floating helpers in test files.

Named types make ownership and callers visible. Test data construction remains the responsibility of [test data factories](./test-data-factories.md).

**Rules:**

- Keep shared helpers in cohesive helper types in the test-support area of `Laravel.Tests/`, using normal C# namespaces.
- Call helpers by their qualified type name and avoid catch-all helper types.
- Do not declare new file-level or nested helper functions in test files.
- Move existing file-level helpers to a helper type when changing their file.
- A helper can compose a multi-entity scenario, but must not wrap or re-default a single entity's factory.

**Example:** Call `RouteTestSupport.CreateHost()` from a named support type rather than duplicating a host-construction helper in test files.

> Severity for plan review: **BLOCK**.

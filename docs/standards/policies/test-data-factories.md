# Test data factories

Use shared factories or builders with named states for recurring test entities.

A shared factory keeps valid defaults and variations together instead of duplicating object assembly throughout tests.

**Rules:**

- Give recurring test entities a shared factory or builder and name meaningful states.
- Prefer named states to bags of overrides; keep relationship setup in the factory unless the relationship is under test.
- Do not wrap a single factory in a per-file helper. Shared test logic follows [test helper classes](./test-helper-classes.md).
- Assert values set explicitly by the test, not incidental factory defaults.

**Example:** Use a shared builder's named state for a recurring route setup rather than repeating the same multi-property construction in each test file.

> Severity for plan review: **BLOCK**.

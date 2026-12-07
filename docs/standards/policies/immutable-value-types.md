# Immutable value types

Represent identity-free values with immutable types so changes produce new values instead of mutating shared state.

Immutable values prevent a caller from changing a value another part of the program still relies on.

**Rules:**

- Prefer immutable C# value types and immutable records for points in time, quantities, and other identity-free concepts.
- Use `DateTimeOffset`, `DateOnly`, `TimeOnly`, and `TimeSpan` as appropriate; their operations return new values.
- Use immutable collections or read-only contracts when values must not change after publication.
- Express immutability in signatures and ensure serialization and persistence preserve the intended contract.
- Convert mutable existing values when changing the surrounding code.

**Example:** Assign `var expiresAt = issuedAt.AddDays(30);` rather than modifying a shared mutable date object.

> Severity for plan review: **WARN**.

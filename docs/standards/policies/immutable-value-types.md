# Immutable value types

Represent identity-free values with immutable types so changes produce new values instead of mutating shared state.

Immutable values prevent a caller from changing a value another part of the program still relies on.

**Rules:**

- Prefer immutable C# value types and immutable records for points in time, quantities, and other identity-free concepts.
- Use `DateTimeOffset`, `DateOnly`, `TimeOnly`, and `TimeSpan` as appropriate; their operations return new values.
- Prefer constructing immutable values directly. For immutable contracts, use immutable types in signatures and map stored or serialized data back to those types.
- Use immutable collections or read-only contracts when values must stay fixed after publication. A read-only view still reflects changes to its backing
  collection, so prevent further writes or publish an immutable snapshot.
- Convert mutable existing values when changing the surrounding code.

**Example:** Assign `var expiresAt = issuedAt.AddDays(30);` rather than modifying a shared mutable date object.

> Severity for plan review: **WARN**.

# Forwarding and compatibility

Call the operation that owns behavior directly, while preserving meaningful boundaries and supported public contracts.

Pass-through aliases add indirection, but removing a published entry point can break consumers who cannot migrate in the same change.

**Rules:**

- Do not add aliases that forward unchanged inputs and results when the caller can use the existing operation.
- When changing an internal signature, migrate callers you control and their tests together. Preserve the tests' behavioral assertions.
- Check registrations, bindings, and argument evaluation before removing an entry point or ignored parameter. An ignored argument can still have side effects.
- Keep entry points that translate inputs, set meaningful defaults, enforce rules, or protect an owner's boundary.
- Honor published compatibility promises and independently deployed clients. Confirm support before removing an old signature.

**Example:** Remove a local alias for a published pricing operation, but retain the public pricing method that hides the pricing module's internals.

> Severity for plan review: **WARN**.

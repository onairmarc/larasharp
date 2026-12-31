# Simplicity first

Prefer the simplest implementation that satisfies the requirement without speculative abstraction or configuration.

Unneeded interfaces, factories, and flags add indirection and maintenance costs before they have a concrete purpose.

**Rules:**

- Do not add an interface for one implementation unless mocking is an explicit goal.
- Do not add a configuration flag for a single production behavior.
- Do not add fallbacks, compatibility shims, or default branches for cases that cannot occur.
- Before adding an abstraction, check whether the framework or .NET already provides the operation. Do not extract an abstraction for one caller.
  A service method protecting an owned domain boundary is an exception; see
  [module isolation](./module-isolation.md).
- Delete dead code instead of commenting it out.
- Keep a bug fix scoped to the requested behavior rather than surrounding cleanup.

**Example:** Use a concrete class for a single internal implementation instead of adding a factory and interface for a hypothetical second implementation.

> Severity for plan review: **WARN**.

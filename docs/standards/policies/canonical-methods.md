# Canonical methods

Give each domain one owner and each domain operation one canonical implementation of its rules.

When entry points duplicate a decision, they can disagree after a change. A single owner keeps the decision and its effects together.

**Rules:**

- Find the owner of the state and rules before implementing an operation. Reuse its operation or add the behavior there.
- Let entry points translate inputs and results; keep shared decisions and effects in the owning operation.
- Keep similar code separate when it answers a different domain question.
- Preserve necessary replicas and independent fallback mechanisms. The owner defines when fallbacks apply and what outcome callers can rely on.
- Keep failover independent of the failed component. For example, a standby worker must be able to retry without asking the failed worker for its state.

**Example:** In [ApplicationBuilder](../../../src/LaraSharp/Foundation/ApplicationBuilder.cs), `WithAuthentication()` selects the default user and calls
`WithAuthentication<User>()`. The generic overload checks the database prerequisite and prevents duplicate registration. A change to either check applies to custom users
too.

> Severity for plan review: **BLOCK**.

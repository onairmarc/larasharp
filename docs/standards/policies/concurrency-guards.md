# Concurrency guards

Use entity-scoped distributed locks when work across processes needs mutual exclusion.

A dedicated lock keeps long-running coordination separate from the database transaction that protects atomic writes.

**Rules:**

- Set an explicit lock time-to-live and wait timeout. Reserve row locks for atomic multi-row writes in a single transaction.
- Scope keys to the protected entity and follow [cache key naming](./cache-key-naming.md).
- Do not hold a lock over an unbounded operation. Set a timeout for each external call. The lock lifetime must exceed the call timeout and cover the entire
  bounded critical section, including retries. Keep the operation idempotent.
- Use a transaction when multiple database writes must succeed or roll back together.
- Do not stack a row lock and distributed lock on the same critical section.
- For shared state within a process, follow [thread safety](./shared-state-thread-safety.md) instead.

**Example:** Protect a bounded invoice operation with an entity-scoped distributed lock and keep the transaction limited to the atomic database writes.

> Severity for plan review: **WARN**.

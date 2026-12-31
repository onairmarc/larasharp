# Concurrency guards

Use entity-scoped distributed locks when work across processes needs mutual exclusion.

Choose the simplest guard that covers the whole operation. A short transaction can protect database-only writes when the provider supports the required
isolation. Holding a row lock during a slow external call ties up a database connection for the duration of the call.

**Rules:**

- Set an explicit lock time-to-live and wait timeout. Reserve row locks for atomic multi-row writes in a single transaction.
- Scope keys to the protected entity and follow [cache key naming](./cache-key-naming.md).
- Do not hold a lock over an unbounded operation. Set a timeout for each external call. The lock lifetime must exceed the call timeout and cover the entire
  bounded critical section, including retries. Keep the operation idempotent.
- Use a transaction when multiple database writes must succeed or roll back together.
- Do not stack a row lock and distributed lock on the same critical section.
- For shared state within a process, follow [thread safety](./shared-state-thread-safety.md) instead.

**Example:** If two processes can charge invoice 123, use `billing:invoice_charge:123` to coordinate the bounded payment call and the local writes. Reuse the
same payment operation ID on retries. Open the database transaction only to record the payment and update the invoice together. Invoice 124 can proceed
independently.

> Severity for plan review: **WARN**.

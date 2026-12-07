# Background jobs

Background work must be replay-safe, declare its retry behavior, and carry the correct execution context.

Workers can crash after an effect succeeds but before acknowledging the job. Retrying must not repeat that effect, and context must not leak between jobs.

**Rules:**

- Make effects idempotent across retries, including after a successful effect and a failed acknowledgment. A lock alone does not deduplicate later attempts.
- Declare retry count, backoff, and timeout for each job.
- Propagate the dispatching scope's context; when crossing scopes, establish the correct context and restore it afterward.
- Pass typed transfer objects or primitive scalars, not serialized live domain objects.
- Let failures reach retry handling; never swallow failures to report success.
- Avoid routine start and completion logs. Report actionable failures once and record meaningful business events where they occur.
- Use [concurrency guards](./concurrency-guards.md) for overlap, [transfer objects](./data-transfer-objects.md) for payloads, and
  [error handling](./error-handling.md) for failure reporting.

**Example:** Store a payment's operation ID atomically with the effect. A retry with the same ID observes the completed operation instead of charging again.

> Severity for plan review: **WARN**.

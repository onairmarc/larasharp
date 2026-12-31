# Background jobs

If a component dispatches background jobs, make each job replay-safe, declare its retry behavior, and carry the correct execution context.

Workers can crash after an effect succeeds but before acknowledging the job. Retrying must not repeat that effect, and context must not leak between jobs. The
example app registers [DevelopmentUserSeeder](../../../src/LaraSharp.ExampleApp/Database/Seeders/DevelopmentUserSeeder.cs) as an `IHostedService`. It runs at
startup and supplies no queue or retry policy.

**Rules:**

- Make effects idempotent across retries, including after a successful effect and a failed acknowledgment. A lock alone does not deduplicate later attempts.
- Declare retry count, backoff, and timeout for each job. Review any defaults against the consequences of replay and override unsuitable settings.
- Propagate the dispatching scope's context. Keep inherited context within that scope. When crossing scopes, set the correct context for each iteration and
  restore the previous context afterward.
- Pass typed transfer objects or primitive scalars, not serialized live domain objects. Choose whether the job needs a snapshot or an ID to load current state.
- Let failures reach retry handling; never swallow failures to report success.
- Avoid routine start and completion logs. Report actionable failures once and record meaningful business events where they occur.
- Use [concurrency guards](./concurrency-guards.md) for overlap, [transfer objects](./data-transfer-objects.md) for payloads, and
  [error handling](./error-handling.md) for failure reporting.

**Example:** Suppose an account credit job allows two retries after delays of one and five seconds, with a ten-second timeout per attempt. In the dispatching
account's context, record the operation ID atomically with the credit. If acknowledgment fails, the retry finds that completed operation and skips the credit.

> Severity for plan review: **WARN**.

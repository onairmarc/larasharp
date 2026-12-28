# Error handling

Use exceptions for exceptional failures, return values for expected outcomes, and never silently swallow failures.

An unreported failure can look like success while leaving data or work incomplete. Handle errors only where the handler can take meaningful action.

**Rules:**

- Catch the narrowest exception a layer can act on. Let unhandled failures reach the consuming host's reporting boundary.
- Do not return an empty value from an exception handler as false success. Log a safely ignored failure with its reason and return an explicit fallback.
- Report a failure once at the first useful boundary; avoid duplicate reports in later handlers.
- Return an explicit result for expected misses or validation outcomes rather than raising and catching exceptions for control flow.
- Follow [input validation](./input-validation.md) at external boundaries. [Background jobs](./background-jobs.md) must propagate failures for retry.
- Translate domain failures into appropriate messages or responses at user-facing boundaries without reporting them twice.

**Example:** Return a not-found result for a missing optional route; let an unexpected host failure propagate instead of catching `Exception` and returning
success.

> Severity for plan review: **BLOCK**.

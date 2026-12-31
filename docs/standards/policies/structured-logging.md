# Structured logging

Use structured logging with static message templates, useful context, and no sensitive data.

Structured events can be searched and correlated without embedding changing values in message text. The consuming host controls logging providers and
destinations. Use [the write-side contract](#the-write-side-contract) to add events and [the read-side playbook](#the-read-side-playbook) to investigate them.

**Rules:**

- Use the host's `Microsoft.Extensions.Logging` abstractions and obtain loggers through dependency injection.
- Use static message templates with named properties; prefix messages with the originating component in brackets, such as `[LaraSharp]`.
- Include useful context and choose the level deliberately. At `Information` and above, include all [applicable correlation fields](#required-context-fields).
- Never log credentials, tokens, or personal data. On unauthenticated routes, also exclude full request and response bodies.
- Do not select a sink at the call site or use console output or debug dumps for logging.
- Check which context is already provided before adding it. For work across scopes, establish and restore the correct context for each iteration.
- Report failures and business events once at the layer that owns the outcome; see [error handling](./error-handling.md).
- Summarize high-volume work instead of logging each item. At every level, check `logger.IsEnabled(level)` before building expensive log values.

**Example:**

```csharp
logger.LogInformation("[LaraSharp] Route definition mapped: {DefinitionType}", definitionType);
```

> Severity for plan review: **BLOCK**.

---

## The write-side contract

Use `ILogger<T>` from dependency injection. Record a static event description and named values. The host configures providers, filtering, and destinations.

### Required context fields

For events at `Information` and above, include the trace ID when a trace is active and the operation ID when the operation has one. Use the host's field names
and check what its logging scopes already supply. Add only missing values. For a batch that spans operations, use a separate `BeginScope` for each iteration
and dispose it before the next one. Do not invent identifiers.

### Log levels

| Level       | Use                                 |
|-------------|-------------------------------------|
| Error       | An actionable failure               |
| Warning     | Recoverable degradation or fallback |
| Information | A meaningful event                  |
| Debug       | Gated diagnostic detail             |
| Trace       | High-volume local diagnosis         |

## The read-side playbook

1. Use the consuming host's configured log destination and filter by the relevant `[LaraSharp]` component prefix.
2. Narrow by the most specific available [correlation field](#required-context-fields), then inspect surrounding warnings and errors.
3. Compare related events for the same identifier before tracing the relevant code path.

For example, if you see `[LaraSharp] The migration history table already exists.`, filter by the same operation or trace ID to check whether a later migration
failed. The warning alone does not establish the outcome.

Logs describe discrete events; use the host's metrics or tracing tools for throughput, latency, and detailed request traces. Sensitive payloads do not belong in
logs.

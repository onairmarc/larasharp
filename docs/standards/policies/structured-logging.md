# Structured logging

Use structured logging with static message templates, useful context, and no sensitive data.

Structured events can be searched and correlated without embedding changing values in message text. The consuming host controls logging providers and destinations.

**Rules:**

- Use the host's `Microsoft.Extensions.Logging` abstractions and obtain loggers through dependency injection.
- Use static message templates with named properties; prefix messages with the originating component in brackets, such as `[Laravel]`.
- Include useful context and choose the level deliberately. Do not log credentials, tokens, personal data, or full unauthenticated request bodies.
- Do not select a sink at the call site or use console output as a logging mechanism.
- Check which context is already provided before adding it. For work across scopes, establish and restore the correct context for each iteration.
- Report failures and business events once at the layer that owns the outcome; see [error handling](./error-handling.md).
- Summarize high-volume work instead of logging each item and guard expensive debug logging.

**Example:**

```csharp
logger.LogInformation("[Laravel] Route definition mapped: {DefinitionType}", definitionType);
```

> Severity for plan review: **BLOCK**.

---

## The write-side contract

Use `ILogger<T>` from dependency injection. Record a static event description and named values, and let the host configure providers, filtering, and destination.
Include identifiers that are available and useful, such as a trace identifier or the affected operation's identifier. Do not invent ambient context or duplicate
fields already supplied by the host.

| Level       | Use                                 |
|-------------|-------------------------------------|
| Error       | An actionable failure               |
| Warning     | Recoverable degradation or fallback |
| Information | A meaningful event                  |
| Debug       | Gated diagnostic detail             |
| Trace       | High-volume local diagnosis         |

## The read-side playbook

1. Use the consuming host's configured log destination and filter by the relevant `[Laravel]` component prefix.
2. Narrow by an available trace or operation identifier, then inspect surrounding warnings and errors.
3. Compare related events for the same identifier before tracing the relevant code path.

Logs describe discrete events; use the host's metrics or tracing tools for throughput, latency, and detailed request traces. Sensitive payloads do not belong in logs.

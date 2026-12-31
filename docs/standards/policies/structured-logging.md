# Structured logging

Use structured logging with static message templates, useful context, and no sensitive data.

Structured events can be searched and correlated without embedding changing values in message text. The consuming host controls logging providers and
destinations. Use [the write-side contract](#the-write-side-contract) to add events and [the read-side playbook](#the-read-side-playbook) to investigate them.

**Rules:**

- Use the host's `Microsoft.Extensions.Logging` abstractions and obtain loggers through dependency injection.
- Use static message templates with named properties; prefix messages with the originating component in brackets, such as `[LaraSharp]`.
- Include useful context and choose the level deliberately. At `Information` and above, include all [applicable correlation fields](#required-context-fields).
- Never log credentials, tokens, or personal data. On unauthenticated routes, also exclude full request and response bodies.
- In GitHub tooling, exclude event bodies, API response bodies, and exception messages. Log the exception type and HTTP status when available.
- Do not select a sink at the call site or use direct console writes or debug dumps for logging.
- Check which context is already provided before adding it. For work across scopes, establish and restore the correct context for each iteration.
- Report failures and business events once at the layer that owns the outcome; see [error handling](./error-handling.md).
- Summarize high-volume work instead of logging each item. At every level, check `logger.IsEnabled(level)` before building expensive log values.

**Example:** Keep the issue number searchable as a named property, even when the console displays only the rendered message.

```csharp
logger.LogInformation("[LaraSharp.Tools] Issue {IssueNumber} was not found.", number);
```

> Severity for plan review: **BLOCK**.

---

## The write-side contract

### Logger entry points and destinations

Inject `ILogger<T>` into services. Keep the prefix in the static template so it survives plain-text output. Pass typed values as arguments without string
interpolation. The logger category lets the host filter noisy components independently of the prefix.

| Component | Prefix | Provider and destination |
|---|---|---|
| Framework | `[LaraSharp]` | The consuming host chooses providers, filters, formats, and destinations in each environment. |
| GitHub tool | `[LaraSharp.Tools]` | [Program.cs](../../../src/LaraSharp.Tools/Program.cs) registers `AddSimpleConsole()` for local and GitHub Actions output. |

For example, `MySqlDatabaseProvider` accepts `ILogger<MySqlDatabaseProvider>`. The tool resolves `ILoggerFactory` from dependency injection for startup
errors and injects typed loggers into commands. Neither the provider nor the commands write directly to the console.

### Required context fields

At `Information` and above, use the host's field names. Check its middleware and logging scopes before adding missing values. LaraSharp assumes no fixed
field names or automatic enrichment across hosts.

| Field | Identifies | Required when |
|---|---|---|
| Trace ID | Related work in a trace | A trace is active |
| Operation ID | One operation within the workload | The operation has an ID |

For a batch that spans operations, use a separate `BeginScope` for each iteration and dispose it before the next one. Do not invent identifiers.

GitHub API failure templates use `IssueNumber`, `PullRequestNumber`, or `Resource` to identify the affected item. `Operation` describes the step, such as
`set pull request milestone`. `FailureType` gives the exception type, and `FailureDetails.HttpStatus` supplies `HttpStatus` when available.

### Log levels

| Level       | Use                                 |
|-------------|-------------------------------------|
| Error       | An actionable failure               |
| Warning     | Recoverable degradation or fallback |
| Information | A meaningful event                  |
| Debug       | Gated diagnostic detail             |
| Trace       | High-volume local diagnosis         |

## The read-side playbook

Search the host's configured destination for `[LaraSharp]` or the GitHub Actions job output for `[LaraSharp.Tools]`. For captured local output, use
`grep -F '[LaraSharp]'` or `grep -F '[LaraSharp.Tools]'` on the stream. In plain text, search for the rendered values of the
[context fields](#required-context-fields).

### Did the migration fail?

1. Find `[LaraSharp] The migration history table already exists.` The MySQL provider handles error `1050` during history table creation and continues.
2. Filter by operation ID or trace ID when available. Check later errors and the host's startup or migration result.
3. If a schema change failed, compare the live schema with the `migrations` table before retrying. MySQL may have applied part of the change.

### Why did release sync fail after updating milestones?

1. In the failed step, search for `[LaraSharp.Tools] Failed to` and check `Operation`, `Resource`, `FailureType`, and `HttpStatus`. A read failure precedes
   all writes. A failed `set pull request milestone` can leave earlier updates in place.
2. If the message says `No merged pull request found for release commits`, check the listed commit hashes against the release notes. The command reports
   unmatched commits after writing the matches.
3. Inspect current milestones and correct the failure before rerunning. [Release sync](../../../src/LaraSharp.Tools/README.md) skips pull requests already
   assigned to the target milestone.

### What belongs elsewhere

Use the host's metrics and tracing tools for throughput, latency, and detailed request traces. Use migration history and the live schema to verify database
changes. Keep sensitive payloads out of logs, even when diagnosing failures.

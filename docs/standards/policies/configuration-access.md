# Configuration access

Read environment values at the configuration boundary and give application code typed configuration objects.

Typed configuration makes settings discoverable, testable, and consistent across consumers without scattering string-keyed lookups through business logic.

**Rules:**

- Restrict direct environment reads to configuration setup; application logic and tests use typed configuration.
- Give optional settings sensible defaults. When a required setting is missing, fail with an error that names the setting.
- Never default secrets to real values or log them. See [structured logging](./structured-logging.md).
- Expose settings as typed properties rather than repeated string-keyed lookups; see [typed config objects](./typed-config-objects.md).
- Use the ASP.NET Core host's configuration and dependency injection boundaries rather than inventing a global settings bag.

**Example:** Inject a typed options object and read `options.Timeout` instead of calling `Environment.GetEnvironmentVariable` inside a service.

> Severity for plan review: **BLOCK**.

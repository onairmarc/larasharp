# Configuration access

Read environment values at the configuration boundary and give application code typed configuration objects.

Typed configuration makes settings discoverable, testable, and consistent across consumers without scattering string-keyed lookups through business logic.

**Rules:**

- Restrict direct environment reads to configuration setup; application logic and tests use typed configuration.
- Give optional settings sensible defaults. When a required setting is missing, fail with an error that names the setting.
- Never default secrets to real values or log them. See [structured logging](./structured-logging.md).
- Expose settings as typed properties rather than repeated string-keyed lookups; see [typed config objects](./typed-config-objects.md).
- In hosted apps, register settings through ASP.NET Core configuration and dependency injection at startup. Keep settings out of global state.
- In `LaraSharp.Tools`, keep `Environment.GetEnvironmentVariable` calls in `ToolSettings.FromEnvironment`. Register the resulting settings once in `Program.cs`.

**Example:** In development, the [example app](../../../src/LaraSharp.ExampleApp/Program.cs) registers the `DevelopmentUser` section for options binding:

```csharp
builder.NativeBuilder.Services.Configure<DevelopmentUserOptions>(builder.NativeBuilder.Configuration.GetSection("DevelopmentUser"));
```

When seeding is enabled, `DevelopmentUserSeeder` names `DevelopmentUser:Email` and `DevelopmentUser:Password` in the error if either is missing. It never
prints their values.

The [GitHub tool](../../../src/LaraSharp.Tools/ToolSettings.cs) defaults `GITHUB_API_URL` to `https://api.github.com` when unset. It requires `GITHUB_TOKEN`
for every command. Only `release-sync` can run without `GITHUB_EVENT_PATH`.

> Severity for plan review: **BLOCK**.

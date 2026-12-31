# Typed config objects

Read configuration once when constructing a typed configuration object, and let consumers read its properties.

As with [data transfer objects](./data-transfer-objects.md), typed properties show the contract. Configuration objects also read settings during construction
or binding, so consumers can use the values without repeating lookups.

**Rules:**

- Assign each typed property from one [configuration read](./configuration-access.md) at construction or binding.
- Obtain configuration objects through dependency injection.
- Do not wrap individual settings lookups in getter methods.
- Add methods only when they perform work such as deriving or formatting a value.
- Use typed accessors and property types that reflect the values.

**Example:** The [development user seeder](../../../src/LaraSharp.ExampleApp/Database/Seeders/DevelopmentUserSeeder.cs) receives
`IOptions<DevelopmentUserOptions> options`. The binder supplies `Enabled` as a `bool`, so the seeder can branch directly:

```csharp
var settings = options.Value;
if (!settings.Enabled)
{
    return;
}
```

In the GitHub tool, `ToolSettings.FromEnvironment` parses and normalizes `GITHUB_API_URL` once. The client and origin guard use the same `Uri` from
`settings.ApiBaseUri`. A `GetApiBaseUri()` method that rereads the environment on each call could give them different origins.

> Severity for plan review: **BLOCK**.

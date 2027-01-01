---
slug: /configuration
---

# Configuration

- [Accessing Configuration Values](#accessing-configuration-values)
- [Environment Configuration](#environment-configuration)

## Accessing Configuration Values

Suppose you want to change the name of your [bookshop](installation.md) without rebuilding the application. Add a `Shop` section to the top level of
`appsettings.json`, alongside `Logging`:

```json
{
  "Shop": {
    "Name": "Paperback Corner"
  }
}
```

Replace the home route in `Routes/Web.cs` with the following:

```csharp
routes.Get("/", (IConfiguration config) => $"Welcome to {config["Shop:Name"]}!");
```

Visit `/` to see `Welcome to Paperback Corner!`. ASP.NET Core supplies `IConfiguration` when it calls the handler. The colon separates the section
name from the key. To read the same value during startup, use `builder.NativeBuilder.Configuration["Shop:Name"]` in `Program.cs`.

## Environment Configuration

To try a different name locally, stop the server and pass a setting on the command line:

```sh
dotnet run --no-launch-profile -- --urls http://localhost:5180 --Shop:Name "The Reading Room"
```

Refresh `/`. You'll see `Welcome to The Reading Room!` even though the JSON file still says `Paperback Corner`.

For a setting that varies by deployment, set the `Shop__Name` environment variable. ASP.NET Core translates the double underscore to a colon.
With the default host, command-line values take precedence over environment variables, which take precedence over `appsettings.{Environment}.json`
and then `appsettings.json`.

Keep passwords out of committed settings files. See [database configuration](../database/getting-started.md) for the connection settings LaraSharp reads.

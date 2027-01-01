# Example app

This small ASP.NET Core application exercises the application builder, native route groups, and generated service registrations. `Program.cs` explicitly selects
`ExampleServiceProvider`, which registers the greeting used by `/api/hello`. Installing a package alone does not register its provider, and automatic provider
discovery is not implemented. See the [library guide](../LaraSharp/README.md) for lifecycle and ordering rules. It also selects `ExamplePackageServiceProvider`
from the separate [example package](../LaraSharp.ExamplePackage/README.md). That provider registers its own service and the `/example-package/hello` route; the
app does not register the package's route directly. The bootstrap awaits `builder.BuildAsync()` and then calls `app.RunAsync()`. The native run loop disposes
the host once entered, including on startup failure. A synchronous URL setup failure before the run loop starts leaves disposal to the caller. Code that builds
without running the app can use `await using var app = await builder.BuildAsync();` and access native APIs through `app.NativeApp`.

The `LaraSharp.ExampleApp` launch profile in `Properties/launchSettings.json` selects MySQL. Before running the app, create
`src/LaraSharp.ExampleApp/appsettings.Development.json` with the connection details for an existing database on your MySQL server:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "<your local connection string>"
  }
}
```

The file is ignored by Git. The connection string remains plaintext, so use development credentials.

```sh
dotnet run --project src/LaraSharp.ExampleApp
```

The framework reads these settings through ASP.NET Core configuration. MySQL 8.0.0 is the default server version; set `Database__MySqlServerVersion` in the
profile if your server differs. Environment variables and command-line arguments override the local JSON settings. Launch-profile values override shell
environment variables. For CI or other environments that supply their own values, use `dotnet run --project src/LaraSharp.ExampleApp --no-launch-profile` and
set `Database__Provider` and `ConnectionStrings__DefaultConnection`. A directly launched executable also needs those settings supplied externally. These
settings are separate from `LARAVEL_TEST_MYSQL`, which configures the test suite.

The `LaraSharp.ExampleApp` launch profile starts the app at `http://localhost:5180` in the Development environment. Select the profile in an IDE or run the
command above. Open the home page, visit `http://localhost:5180/api/hello`, or visit `http://localhost:5180/api/users/42` for the service response. For database
setup, select the application and package model registries explicitly with `WithDatabase`; use the same selections for EF design-time tooling and runtime.
`Program.cs` calls `WithMigrations` for the app's migrations, including `LinkPackageNotes`, then selects the package provider, which registers its own
migration. Each migration defines its stable name and factory in its `Registration` property. The example opts in to startup migrations, which require MySQL
configuration.

### Sign in locally

`Program.cs` and `ExampleDbContextFactory` both call `WithAuthentication()`, `WithApiTokens()`, and `WithRBAC()` to include users, personal access tokens,
and grants in the EF model.
The app calls `MigrateOnStartup()` to apply pending migrations before the development seeder runs. See
[browser authentication](../LaraSharp/README.md#browser-authentication) for custom users and how to opt out of auth migrations.

The app has no default account. To create one, add this top-level section to `appsettings.Development.json` and replace both placeholders:

```json
{
  "DevelopmentUser": {
    "Enabled": true,
    "Email": "<your email address>",
    "Password": "<at least six characters, including an uppercase letter, a lowercase letter, a digit, and a non-alphanumeric character>"
  }
}
```

Only the Development environment registers the startup service. After migrations run, it creates the account through `UserManager<User>` if the email is new. It
leaves existing accounts unchanged. Remove the section after the first successful startup to clear the plaintext password from the file. The account stays in
the database.

Open [your profile](http://localhost:5180/profile). The app redirects guests to `/login` and returns them to a local `ReturnUrl` after sign-in. Select
**Remember me** for a persistent cookie. Use **Sign out** on the profile page to end the session. Both forms include an antiforgery token.

### Check widget access

`GET /api/widgets/{id}` requires `widgets.view`. A bearer token must also allow that same name. The development account starts without roles.
Resolve `IRBAC<User>` in a trusted scope, call `await access.ForRole("reader").GivePermissionAsync("widgets.view")`, then assign the role with
`await access.ForUser(user).AssignRoleAsync("reader")` or `await access.ForServiceAccount(account).AssignRoleAsync("reader")`.
The [widget route](Routes/WidgetRoutes.cs) loads the record and checks [WidgetPolicy](Policies/WidgetPolicy.cs). Missing and out-of-stock widgets both
return 404. See [authorization](../LaraSharp/README.md#authorization) for role assignments and scoped checks.

### Try a personal access token

Sign in and run this on the profile page in the browser console. The example issues a token with `profile:read`, uses it without the session cookie, and revokes
it. The credential stays inside the function. The app also maps `GET /csrf-cookie` for [first-party SPAs](../LaraSharp/README.md#first-party-spas).

```js
await (async () => {
  const { token: csrf } = await (await fetch("/csrf-token")).json();
  const response = await fetch("/tokens", { method: "POST", headers: { RequestVerificationToken: csrf } });
  const { token } = await response.json();
  const client = { credentials: "omit", headers: { Authorization: `Bearer ${token}` } };
  try {
    console.log(await (await fetch("/api/user", client)).json());
  } finally {
    await fetch("/api/token", { ...client, method: "DELETE" });
  }
})();
```

### Call the API from the browser

After signing in through `/login`, open [GET /api/user](http://localhost:5180/api/user) in the same browser. The browser sends your sign-in cookie on
same-origin requests. You'll see JSON like `{"id":42,"email":"alex@example.com"}`. Guests receive HTTP 401.

For writes, [AccountRoutes](Routes/AccountRoutes.cs) maps `GET /csrf-token` at the site root. It returns JSON like `{"token":"..."}`. Fetch a fresh token after
signing in or out, then send it in the `RequestVerificationToken` header. The login form's token belongs to the guest identity.

For example, if you added a `POST /api/notes` endpoint that accepts JSON, you could call it from the profile page like this:

```js
const { token } = await (await fetch("/csrf-token")).json();
await fetch("/api/notes", {
  method: "POST",
  headers: {
    "Content-Type": "application/json",
    RequestVerificationToken: token,
  },
  body: JSON.stringify({ text: "Review the draft" }),
});
```

### Explicit migrations

The built-in LaraSharp database provider supports Pomelo MySQL; a consumer can replace it with an implementation for its configured EF provider. With MySQL
configured, add `builder.MigrateOnStartup()` before `BuildAsync()` to apply pending migrations during startup. Alternatively, use a separate explicit operation
with a MySQL connection:

```csharp
using LaraSharp.Database.Migrations;
using LaraSharp.ExampleApp.Database;
using LaraSharp.ExampleApp.Database.Migrations;
using LaraSharp.ExamplePackage.Providers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

var builder = LaraSharp.Application.Configure(args)
    .WithDatabase<ExampleDbContext>(
        options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
    .WithAuthentication()
    .WithApiTokens()
    .WithMigrations(
        CreateWidgets.Registration,
        AddWidgetDescription.Registration,
        LinkPackageNotes.Registration)
    .WithProvider<ExamplePackageServiceProvider>();
await using var app = await builder.BuildAsync();
await using var scope = app.NativeApp.Services.CreateAsyncScope();
var runner = scope.ServiceProvider.GetRequiredService<MigrationRunner>();
var applied = await runner.MigrateAsync(cancellationToken);
// Call separately when rolling back the latest batch:
var reversed = await runner.RollbackAsync(cancellationToken);
```

The app, auth, and selected package share the `migrations` table. Entries have stable names and batch numbers; pending entries run in ordinal name order and
rollback reverses the latest batch in recorded order. MySQL DDL can commit partially. After a failure, inspect the schema and LaraSharp history before recovery
or retry. Native EF migrations and SQLite behavior remain separate; see the [library guide](../LaraSharp/README.md#migrations). The example app and its EF
design-time factory use the same framework database configuration and model selections. An explicit database callback overrides that configuration.

The bootstrap mounts `ApiRoutes` with `WithRoutes<ApiRoutes>(prefix: "/api")`; its routes use relative paths. The prefix defaults to `""`, is explicit startup
configuration, and is not hot-reloaded. It does not imply API middleware, statelessness, or authentication. Its callback group's explicitly configured
middleware runs only on selected group members, not unrelated routes, 404s, or 405s. Move routes into a callback when migrating from prefix-wide middleware; use
the native host pipeline when all requests under a path need middleware. Native authorization can run before endpoint middleware, so endpoint middleware cannot
establish identity for native authorization. The example chains four middleware types in registration order. The analyzer generates scoped registrations for
those types and the `[LaraSharp.Http.Controller]`-marked `UsersController`. The app selects their assembly through `WithRoutes<ApiRoutes>(prefix: "/api")`. The
handler receives the service and route parameter through native binding. Middleware and handler failures reach the ASP.NET Core request boundary.

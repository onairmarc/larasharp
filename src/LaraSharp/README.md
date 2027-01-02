# LaraSharp library

The library provides Laravel-inspired application setup while retaining native ASP.NET Core hosting and routing.

## Structure

| Component           | Source                        | Role                                                      |
|---------------------|-------------------------------|-----------------------------------------------------------|
| Application builder | `Foundation/ApplicationBuilder.cs` | Configures the native host and registers routes       |
| Application         | `Application.cs`              | Wraps the native host                                     |
| Authentication | `Auth/` | Supports Identity cookies and optional personal access tokens through EF Core |
| Authorization | `Auth/Access/` and `Auth/RBAC/` | Evaluates gates, resource policies, roles, and permissions |
| Service provider    | `Foundation/ServiceProvider.cs` | Defines the explicit registration and boot contract     |
| Route definitions   | `Routing/RouteDefinitions.cs` | Defines and registers route classes                       |
| Router              | `Routing/Router.cs`           | Forwards route mapping to the native endpoint builder     |
| Route groups | `Routing/PendingRouteGroup.cs` | Collects prefixes and middleware for callback groups |
| Service registry | `Foundation/GeneratedServiceRegistryAttribute.cs` | Connects [generated registrations](../LaraSharp.Generators/README.md) to host setup |
| Controller marker | `Http/ControllerAttribute.cs` | Selects controllers for scoped registration |
| Database | `Database/Migrations/` and `Database/Schemas/` | Run registered migrations and build schema operations |
| Project             | `LaraSharp.csproj`              | Declares the target framework and ASP.NET Core reference  |

## Key components

### Upgrade authentication and API tokens

This release breaks source and binary compatibility. Rebuild and redeploy every app and library that uses the changed APIs, including packages that call them
with positional arguments.

- Replace `WithAuth()` with `WithAuthentication()` and `WithAuth<TUser>()` with `WithAuthentication<TUser>()` in startup and design-time factories. Both old
  overloads were removed. Keep the same options callback and call order.
- On `ApiTokens<TUser>`, `CreateTokenAsync`, `GetTokensAsync`, `RevokeTokenAsync`, and `RevokeAllTokensAsync` now take `IPrincipalIdentity owner` in place of
  `TUser user`. A saved user still works positionally. Change named arguments from `user:` to `owner:`, as in these examples:

  ```diff
  -await tokens.CreateTokenAsync(user: user, name: "Reports", abilities: ["reports:read"]);
  +await tokens.CreateTokenAsync(owner: user, name: "Reports", abilities: ["reports:read"]);
  -await tokens.GetTokensAsync(user: user);
  +await tokens.GetTokensAsync(owner: user);
  ```

- `PersonalAccessToken.UserId` changed from `long` to `long?`. A valid token has exactly one owner: `UserId` or `ServiceAccountId`. `CreatedBy` records the
  issuing user when available. For human-only routes, add `.RequireUser()` after `.RequireApiAuth()`. In code that reads token records, check
  `token.UserId is long userId` before loading a user. Handle `token.ServiceAccountId` separately. IDs can overlap, so keep the owner type with the ID.

### Browser authentication

Authentication identifies the user making a request. Use `WithAuthentication()` for `LaraSharp.Auth.User`. For a custom account, derive your user type from
`LaraSharp.Auth.Authenticatable` and call `WithAuthentication<TUser>()`. Both overloads add the selected type to the EF model and register the framework's
`202612280001_create_users` migration. Use the same user type at design time, at runtime, and in `Auth<TUser>`.

The migration creates `users` with a generated `long` ID, a unique index on `normalized_email`, and the remaining Identity columns. Add custom fields in later
application migrations. Only `MigrationRunner.MigrateAsync()` or `MigrateOnStartup()` applies pending migrations. If your app manages the users table, set
`options.RegisterMigrations = false` in `WithAuthentication` to skip the users migration. The EF model and other migrations stay registered.

```csharp
var builder = LaraSharp.Application.Configure(args)
    .WithDatabase<AppDbContext>()
    .WithAuthentication(options => options.LoginPath = "/login")
    .WithRoutes<WebRoutes>();
```

Call `WithAuthentication` once after `WithDatabase`. The app owns the [account routes](../LaraSharp.ExampleApp/Routes/AccountRoutes.cs). With no `LoginPath`, a
challenge returns 401. A configured login path receives the intended URL in `ReturnUrl`. Validate it with `RedirectHttpResult.IsLocalUrl` and use
`Results.LocalRedirect` after login. Use `.RequireAuthorization()` for protected pages and `.RequireApiAuth()` for [API requests](#same-origin-api-requests).
Access denied returns 403. Use `.Guest()` from `LaraSharp.Auth` on public login routes to redirect signed-in users to `AuthenticatedPath` (default `/`). Guest
checks and user lookups use the application identity even when another authentication scheme adds an identity to the request.

Group routes by who can use them. In [AccountRoutes](../LaraSharp.ExampleApp/Routes/AccountRoutes.cs), anyone can request a CSRF token, guests can sign in, and
signed-in users can view their profile or sign out:

```csharp
routes.Get("/csrf-token", IssueCsrfToken);

routes.Group(guest =>
{
    guest.Get("/login", ShowLoginForm);
    guest.Post("/login", LoginAsync);
}).Guest();

routes.Group(account =>
{
    account.Get("/profile", ProfileAsync);
    account.Post("/logout", LogoutAsync);
}).RequireAuthorization();
```

Nested groups inherit authorization. Keep public routes outside the protected group, even when they share a URL prefix. If a route needs the group's other
middleware, `.AllowAnonymous()` lets it bypass all authorization policies, including the fallback policy. Antiforgery checks still apply.

Inject `Auth<User>` into handlers. Use `Check()`, `Guest()`, `Id()`, and `UserAsync()` for the current request. `AttemptAsync(email, password, remember)`
returns an Identity `SignInResult`. `ValidateAsync(email, password)` checks credentials without issuing a cookie. Both count toward a limit of five attempts per
minute per normalized email and client address (IPv6 /64) on each host. Identity also tracks failed attempts and lockout in the database. Return the same public
error for failed attempts. Use `UserManager<User>.CreateAsync(user, password)` to create users and Identity methods to change passwords. `LoginAsync` and
`LoginUsingIdAsync` bypass credential and lockout checks. Only use them with an independently verified identity.

`LogoutAsync()` clears the current browser cookie and request identity. It doesn't revoke copies of the cookie. Use `UserManager<User>.UpdateSecurityStampAsync`
to revoke all existing cookies for a user. Each cookie-authenticated request checks the stored stamp and account existence. EF reuses the tracked user for
`UserAsync()`. Session tickets slide with activity and default to two hours. Remembered tickets have a fixed lifetime of up to 400 days. Set `SessionLifetime`
and `RememberLifetime` to change these defaults. Use HTTPS outside Development. Share ASP.NET Core Data Protection keys across replicas.

If most requests only need the user ID, set `builder.WithAuthentication(options => options.UseSecurityStampProjection = true)`. The built-in Identity services
then fetch only the stamp on each cookie check. Reading the full user later in the request takes another query. Custom Identity managers and stores keep their
own validation path.

`WithAuthentication` installs authentication, authorization, and antiforgery middleware before application providers boot. Include a token from
`IAntiforgery.GetAndStoreTokens` in forms or the `RequestVerificationToken` header. Request a fresh token after identity changes. Mapped endpoints require
antiforgery validation for methods other than GET, HEAD, and OPTIONS, including login and logout. Reserve `.DisableAntiforgery()` for endpoints that don't rely
on browser credentials. The `/api` prefix doesn't change these rules.

#### Same-origin API requests

Use the same `WithAuthentication()` setup for pages and same-origin API calls. The browser sends the sign-in cookie automatically. The
[example API](../LaraSharp.ExampleApp/Routes/Api.cs) protects one endpoint:

```csharp
using LaraSharp.Auth;

api.Get("/user", CurrentUserAsync).RequireApiAuth();
```

After [signing in](../LaraSharp.ExampleApp/README.md#sign-in-locally), `GET /api/user` returns the user's `id` and `email` as JSON. Guests receive HTTP 401.

To protect every endpoint in a group, chain `.RequireApiAuth()` after the callback. The `/api` prefix alone only sets the path.

```csharp
routes.Prefix("/api").Group(api =>
{
    api.Get("/user", CurrentUserAsync);
    api.Get("/notifications", NotificationsAsync);
}).RequireApiAuth();
```

Without API tokens, `RequireApiAuth()` combines `.RequireAuthorization().DisableCookieRedirect()` and preserves the builder type. Use either convention
separately when you need only one. `.DisableCookieRedirect()` alone doesn't require authorization.

Before a JSON write, fetch a fresh token from `GET /csrf-token`, which the app maps in `AccountRoutes`. Send the `token` field from the JSON response in the
`RequestVerificationToken` header. See the [example request](../LaraSharp.ExampleApp/README.md#call-the-api-from-the-browser).

### API tokens

Call `WithApiTokens()` once after `WithAuthentication()` or `WithAuthentication<TUser>()`. Repeat these calls in the EF design-time factory. The migrations
create `personal_access_tokens` and `service_accounts`, then upgrade existing user tokens to support both owner types. Set `RegisterMigrations = false` if you
manage the schema yourself. Database-backed RBAC also registers the shared service account table.

Before rolling back `202612310003_support_service_account_tokens`, pause writes, back up the database, and check the entire latest batch. Reversing this upgrade
keeps user tokens but drops `created_by`. Reversing the original token table migration in the same batch drops all tokens.

1. Record each service account's token names, abilities, and expiration dates securely. Revoke its tokens with `await tokens.RevokeAllTokensAsync(account)`.
2. Verify that every row in `personal_access_tokens` has a `user_id` and no `service_account_id`. Resolve ownerless rows separately. The upgrade rollback stops
   before its own schema changes if this check fails. Inspect the schema and `migrations` history before retrying, since earlier steps may have committed.
3. After upgrading again, restore the accounts and grants, issue replacement tokens, and update clients. Stored hashes can't recover bearer secrets.

```csharp
var builder = LaraSharp.Application.Configure(args)
    .WithDatabase<AppDbContext>()
    .WithAuthentication<User>()
    .WithApiTokens(options =>
    {
        options.TokenPrefix = "myapp_";
        options.Expiration = TimeSpan.FromDays(30);
    });
```

Inject `ApiTokens<User>` to manage credentials for a saved user or service account. Your application decides who can issue tokens and which abilities to grant.
Keep issuance on a session-protected route with antiforgery validation, as in [TokenRoutes](../LaraSharp.ExampleApp/Routes/TokenRoutes.cs). Save or discard
pending changes on the shared `DbContext` before calling `CreateTokenAsync()`. It rejects issuance if changes are pending. The serialized abilities must fit in
65,535 UTF-8 bytes, including JSON escaping.

```csharp
var issued = await tokens.CreateTokenAsync(user, "Reports", abilities: ["reports:read"],
    expiresAt: DateTimeOffset.UtcNow.AddDays(7));
return Results.Ok(new { token = issued.PlainTextToken });
```

Return `PlainTextToken` once over HTTPS. The client sends `Authorization: Bearer <id>|<secret>`. Only the SHA-256 hash of the secret is stored. Keep credentials
out of URLs, logs, and caches. `issued.AccessToken` contains the metadata. Omit `abilities` to grant `*`, or pass `[]` to grant none. Names match exactly,
including case. Tokens have no default expiration. The earlier of `expiresAt` and the global lifetime measured from creation wins.

```csharp
api.Get("/reports", IndexAsync).RequireApiAuth().RequireAnyAbility("reports:read", "reports:admin");
api.Post("/reports", StoreAsync).RequireApiToken().RequireAbilities("reports:read", "reports:create");
```

- `RequireApiAuth()` checks a trusted first-party session first, then a bearer token. `RequireApiToken()` accepts only bearer credentials, even inside a
  `RequireApiAuth()` group. Ordinary `RequireAuthorization()` routes keep the application's default scheme. Missing credentials return 401 and missing abilities
  return 403. With API tokens enabled, API authorization rejects principals that combine different authenticated identities. Only a selected bearer identity skips
  default CSRF checks. Explicit antiforgery requirements still apply.
- `Auth<TUser>.Check()` recognizes either identity. `IdentityAsync()` returns the authenticated user or service account. For service tokens, `Id()` and
  `UserAsync()` return null and `CurrentServiceAccount()` returns the account. `CurrentAccessToken()` returns null for a session. `TokenCan` and `TokenCant` check
  token abilities alone. First-party sessions pass ability checks. Use `RequirePermission` to enforce both the owner's grants and the token limit.
- `GetTokensAsync(user, page: 1, pageSize: 25)` lists newest first, up to 100 per page. `RevokeTokenAsync(user, id)` and `RevokeAllTokensAsync(user)` restrict
  deletion to that owner. `RevokeCurrentTokenAsync()` revokes the requesting token. Browser logout and security stamp changes leave tokens valid.
- By default, every successful token authentication records its usage time. To reduce writes for frequently used tokens, set
  `builder.WithApiTokens(options => options.UsageUpdateInterval = TimeSpan.FromMinutes(1))` when registering tokens. The first use updates the timestamps.
  Later requests within the interval still check revocation, but `LastUsedAt` and `UpdatedAt` can lag behind the latest use.
- Schedule `PruneExpiredAsync()` to remove expired rows. Authentication checks expiration even if cleanup never runs. The token migrations add an index on
  `created_at` for global expiration. If you manage the schema yourself, add this index alongside the existing `expires_at` index.
- For handler tests, import `LaraSharp.Testing` and call `await context.ActingAsAsync(user, "reports:read")` on a test `HttpContext` with scoped request services.
  This sets a request identity without creating a token in the database. Use a real credential to test HTTP authentication.

#### Service accounts

Inject `ServiceAccounts` to create and manage machine identities. A service account has its own roles and tokens, independent of the operator who created them.
To limit a route to human users, chain `RequireApiAuth().RequireUser()`. `RequireServiceAccount()` accepts only a service account's bearer token.

```csharp
var account = await accounts.CreateAsync("Inventory sync");
await rbac.ForRole("inventory-reader").SyncPermissionsAsync("widgets.view", "widgets.list");
await rbac.For(account).AssignRoleAsync("inventory-reader");
var issued = await tokens.CreateTokenAsync(account, "Warehouse", abilities: ["widgets.view"]);
```

`CreatedBy` records the signed-in human issuer, if any. Deleting the issuer clears that reference. Deleting the owner revokes its tokens.
`accounts.SetEnabledAsync(account.Id, false)` blocks issuance and authentication until you reenable the account. Use `tokens.RevokeAllTokensAsync(account)` to
invalidate existing credentials permanently. Service tokens also work without RBAC when routes use standalone ability checks.

#### First-party SPAs

Use the session cookie for first-party browser clients. Map `routes.MapCsrfCookie()` and fetch `GET /csrf-cookie` before login and after each identity change.
Send the readable `XSRF-TOKEN` cookie value in `X-XSRF-TOKEN` on writes, including login. The native `RequestVerificationToken` header still works.

For a frontend on a sibling subdomain, configure both trusted hosts and an explicit ASP.NET Core CORS policy. Only share the readable cookie across a domain
whose subdomains you trust. Leave `CsrfCookieDomain` unset for a host-only cookie.

```csharp
builder.WithApiTokens(options =>
{
    options.StatefulDomains = ["app.example.com", "localhost:5173"];
    options.CsrfCookieDomain = "example.com";
});
builder.NativeBuilder.Services.AddCors(cors => cors.AddDefaultPolicy(policy =>
    policy.WithOrigins("https://app.example.com").AllowCredentials().AllowAnyHeader().AllowAnyMethod()));
```

With configured stateful domains and CORS services, LaraSharp runs `UseCors()` before authentication. Send requests with `credentials: "include"`. The API
checks `Origin`, then `Referer` if absent. Same-origin requests work by default. Requests without either header can use a session unless fetch metadata
indicates a different origin. Configure each development origin, including its port, in both lists when using cross-origin requests.

### Authorization

Authorization decides what an identity may do. Use `WithAuthorization()` to define named gates or select policies explicitly. Add `WithRBAC()` for stored
grants. `WithAuthentication()` registers `IGate` from `LaraSharp.Auth.Access` and enables policy discovery. Import `LaraSharp.Auth` for endpoint extensions.

Successful `WithAuthorization` calls accumulate rules. If a configuration callback throws, discard the builder and start again. The builder rejects further
authorization setup and host construction because the callback may have registered only some of its rules.

```csharp
builder.WithAuthentication()
    .WithRBAC()
    .WithAuthorization(options =>
    {
        options.AddGate("verified", user => user.EmailVerifiedAt.HasValue);
        options.IncludingGuests.AddGate("preview", user => user is null || user.EmailVerifiedAt.HasValue);
        options.AddPolicy<Widget, WidgetPolicy>();
    });
```

For a custom account, pair `WithAuthentication<Member>()` with `WithAuthorization<Member>(...)`. The builder checks that both calls select the same type. All
gate and hook callbacks in the configuration receive that account type. Use `IncludingGuests` to run a callback for guests too. It receives a nullable account.
Class gates and policies opt into guest access with a nullable user parameter on the method itself.

#### Roles and permissions

Inject `IAccess` from `LaraSharp.Auth.RBAC` to check the current identity's global permissions. Use `IRBAC` to select a team or manage assignments. Both
interfaces resolve to the same scoped service by default.

A role groups permissions. Users and service accounts inherit permissions only through their assigned roles. Check permissions for access decisions. Removing
one role leaves grants from other roles in effect. Names are case-sensitive and can't end in a space. Use strings or enums. `[RBACName("widgets.view")]` keeps
the stored name stable through renames. Without the attribute, the member name is the stored value. Enum aliases and undefined values are invalid.

```csharp
await access.ForRole("reader").SyncPermissionsAsync("widgets.view", "widgets.list");

await access.ForTeam(42).For(user).AssignRoleAsync("reader");
bool canView = await access.ForTeam(42).HasPermissionAsync("widgets.view");
```

`HasPermissionAsync`, `HasAnyPermissionAsync`, and `HasAllPermissionsAsync` check the current identity. Each permission must appear in both the owner's grants
and the token's allowed abilities. Sessions and unrestricted tokens use all current grants. Empty checks deny access.

Use `ForRole(name)` to grant, remove, or sync permissions. Use `For(user)` or `For(account)` to assign, remove, or sync roles. Sync replaces assignments in the
selected scope. An empty sync clears them. The EF store creates missing catalog entries on assignment and saves changes through the application's scoped
context. Save or discard unrelated changes before modifying grants.

On MySQL, concurrent assignments reuse the same role or permission by name. The store propagates unexpected duplicate-key errors and deadlocks. Roll back any
caller-owned transaction and retry the whole transaction after a deadlock. Investigate unexpected duplicate keys before retrying.

Custom `IRBACStore` implementations must distinguish users from service accounts using `PrincipalId.IsServiceAccount`. Numeric IDs can overlap.

`access.ForTeam(42)` selects only assignments for team 42. Unscoped checks read only global assignments. Role definitions apply across teams, so manage their
permissions through the unscoped service. Register a scoped `ITenantProvider` to use `access.ForCurrentTenant()`. Without a tenant, checks return false and
writes throw. Resolve tenant membership in trusted application code before selecting a team. A route value alone doesn't prove membership.

`WithRBAC()` adds `roles`, `permissions`, `role_user`, `role_service_account`, `service_accounts`, and `permission_role` to EF. Select it in the design-time
factory too. Positive team IDs identify teams. The database reserves zero for global grants so composite keys prevent duplicate assignments. The scoped EF store
reuses effective grants by identity and team during a request outside transactions. Its writes clear that cache. Other requests see changes on their next
lookup. Cookies and tokens don't carry a copy of these grants.

For endpoints that check a few permissions against large grant sets, `builder.WithRBAC(options => options.CacheGrantsPerRequest = false)` limits each EF
permission query to the requested names. Each check reads the database again and can see changes made during the request. Leave caching enabled for repeated
checks that need the same snapshot. Custom stores manage their own caching.

#### Gates and resource policies

Inject `IGate` to check the current user. Inject `IGate<User>` when you need `gate.ForUser(user)` to check another account without changing the request
identity.

```csharp
bool verified = await gate.AllowsAsync("verified");
bool canCreate = await gate.AllowsAsync<Widget>(Ability.Create);
bool canView = await gate.AllowsAsync(Ability.View, widget);
```

`DeniesAsync` returns the opposite decision. `InspectAsync` returns an `AuthorizationResponse` with a decision, message, and HTTP status. `AuthorizeAsync`
throws on denial. If you already inspected a decision, call `response.Authorize()` to enforce it without evaluating the gate again. Before a response starts,
LaraSharp converts that exception to 403 or to 404 for `DenyAsNotFound()`. It keeps the message out of the HTTP body.

Define public actions on `Policy<User, Widget>` with the user first. Use a nullable user parameter to admit guests. The `canCreate` check above requires a
`Create(User user)` action. For a resource action, take the user and the model and call `gate.AuthorizeAsync(Ability.View, widget)`. See
[WidgetPolicy](../LaraSharp.ExampleApp/Policies/WidgetPolicy.cs). Use `Ability` for standard actions and strings or enums for custom actions. Return `bool` or
`AuthorizationResponse` directly or asynchronously.

The [policy generator](../LaraSharp.Generators/README.md) records mappings in each assembly. `WithRoutes<T>()` selects the assembly for discovery. `AddPolicy`
overrides a discovered mapping for the same model. A typed policy must declare that exact model; standalone classes can also register explicitly. For derived
models and EF proxies, LaraSharp checks the exact type first, then each base class. The first registered policy handles the check, even if it lacks the
requested action. Policies resolve from the request scope. Resource checks require a matching policy action. A named gate or permission with the same name can't
bypass the policy. Gates never fall back to permissions. A `Policy<User, Widget>` applies to human users. Use `Policy<IPrincipalIdentity, Widget>` with
`IPrincipalIdentity` action parameters to accept both users and service accounts.

For a gate with scoped dependencies, register `options.AddGate<ExportGate>("export")` and define `CheckAsync(User user)` on the class. LaraSharp compiles
delegates for class gates and policy methods at host build. A global `options.Before((user, ability, resource) => ...)` can return `true` or `false` to decide
immediately, or `null` to continue. On a matching policy action, `BeforeAsync(User user, string ability)` can do the same. A third model parameter restricts the
hook to instance actions. Use the model to check ownership before granting an override. To defer from an asynchronous hook, return a task that yields `null`.
Returning a null task raises an error.

`options.After((user, ability, resource, response) => ...)` can supply a boolean decision only when the response is null. Otherwise the existing decision
stands. Unresolved checks deny access. Register `options.Evaluated((user, ability, resource, response) => ...)` to observe the final response, including
decisions from `Before`.

#### Route checks and overrides

Use `RequireCan("verified")`, `RequirePermission`, `RequireAnyPermission`, and `RequireAllPermissions` on routes or groups. They require a signed-in LaraSharp
identity and add ASP.NET Core authorization requirements. Each requirement must pass. Route RBAC checks use the global scope. Named gates can return
`DenyAsNotFound()` to send a 404 instead of a 403. Load the resource in the handler before evaluating a policy, as in
[WidgetRoutes](../LaraSharp.ExampleApp/Routes/WidgetRoutes.cs).

When ASP.NET Core binds a trusted model to a minimal API handler, use `RequireCan<Widget>(Ability.View)`. The handler must have exactly one `Widget` parameter.
If it takes several, select one by name with `RequireCan<Widget>(Ability.View, "widget")`. The endpoint filter checks that argument after binding and before
calling the handler. It doesn't load an ID from the database. For ownership checks, load the authoritative record from storage. Never trust owner or tenant
fields submitted by a client.

```csharp
routes.Get("/widgets/{id:long}", ShowAsync)
    .RequireApiAuth()
    .RequirePermission("widgets.view");
```

The bearer token must allow `widgets.view` and its owner must have `widgets.view`. A first-party session still needs the user permission.

Use `builder.AddScoped<IRBACStore, CompanyStore>()` with `WithRBAC(options => options.UseDatabaseStore = false)` to supply external storage and omit the RBAC
models and migration. Set only `RegisterMigrations = false` to keep the EF model and manage the schema yourself. Register `IRBAC`, `IGate<User>`, or
`IPolicyResolver<User>` to replace evaluation services separately. A custom gate implements `ForUser` and `InspectAsync`. The interface derives `AllowsAsync`,
`DeniesAsync`, and `AuthorizeAsync` from the same decision. Framework defaults use `TryAddScoped`.

### Schema expressions

`LaraSharp.Database.Schemas.SchemaExpression` creates immutable numeric and text expression trees. Use `Number(long)` and `Text(string)` for literals,
`NumberColumn(string)` and `TextColumn(string)` for column references, and `Add`, `Subtract`, `Multiply`, `Divide`, or `Concat` to combine expressions.
Arithmetic operators accept numeric operands; `Concat` accepts text operands. Column names must not be null, blank, or contain NUL characters. Text literals
must not be null or contain NUL characters, but may be empty. Binary operands must not be null.

This type only builds and validates expression trees; the migration API does not execute them.

### Migrations

Applications, selected packages, and framework features such as `WithAuthentication` contribute migrations through `WithMigrations`. The host merges them into
one validated registry. Pass each migration's `Registration` directly to `WithMigrations`, or pass a collection such as a `MigrationRegistry`. Keep each
migration's name and factory in its migration class. Implement `Up(Schema)` and, when needed, `Down(Schema)` in a `LaraSharp.Database.Migrations.Migration`; the
default `Down` does nothing. Use `Schema.NativeBuilder` for native EF operations. LaraSharp owns registration, ordering, execution, and history; EF's configured
provider generates the SQL. Native EF migrations, snapshots, tools, and bundles are separate and are not discovered by this runner.

Configure a context with Pomelo MySQL and explicitly select each package provider. The application supplies its own list, and each selected package provider
calls `WithMigrations` in `Register`. Referencing a package alone adds nothing. Migrations run only when explicitly requested; provider registration never runs
them.

To run pending migrations during application startup, opt in before building the host:

```csharp
builder.MigrateOnStartup();
await using var app = await builder.BuildAsync();
```

`MigrateOnStartup()` requires `WithDatabase` and runs migrations in a disposable scope during `BuildAsync`, before providers boot and routes are mapped. A
failure stops the build and disposes the host. Without this option, host build does not run migrations.

```csharp
using LaraSharp.Database.Migrations;
using Microsoft.Extensions.DependencyInjection;

builder.WithMigrations(CreateWidgets.Registration);
builder.WithProvider<MyPackageProvider>();

await using var app = await builder.BuildAsync();
await using var scope = app.NativeApp.Services.CreateAsyncScope();
var runner = scope.ServiceProvider.GetRequiredService<MigrationRunner>();
var applied = await runner.MigrateAsync(cancellationToken);
// In a separate explicit operation: await runner.RollbackAsync(cancellationToken);
```

For example, `CreateWidgets` declares its stable registration alongside its migration operations:

```csharp
using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;

public sealed class CreateWidgets : Migration
{
    public static MigrationRegistration Registration => new("202612190001_create_widgets", () => new CreateWidgets());

    protected override void Up(Schema schema)
        => schema.Create("widgets", table => table.Id());

    public override void Down(Schema schema)
        => schema.Drop("widgets");
}
```

The runner uses the configured context and one scoped `IDatabaseProvider`. The built-in provider supports Pomelo MySQL; consumers can replace it. Both
operations reject a provider whose `EfProviderName` does not match the context's EF provider before opening a connection or constructing migrations. It creates
one `migrations` table with an increasing `id`, stable `migration` name, and `batch`. Names are compared ordinally and case-sensitively, independent of database
collation. Pending entries run in name order in a new batch; repeated calls skip recorded names. An older-named entry registered later still runs if it is
pending. Rollback checks that all entries in the latest batch are registered, then runs `Down` in reverse recorded order. A migration without a `Down` override
leaves its changes intact, but rollback removes its history entry, so a later migration run attempts its `Up` again. Keep released names and migration bodies
stable. Do not run migrations concurrently against the same database.

MySQL can commit DDL implicitly. A failure can leave part of a migration applied without its history entry, while earlier successful entries remain recorded.
Inspect the schema and LaraSharp history before choosing a recovery action or retrying. `Down` cannot recover deleted data. Cancellation and provider failures
propagate. Failures wrapped during an individual migration identify the migration and direction.

Primary-key changes use short-lived Pomelo-named database procedures. If a needed procedure name already exists, the runner stops before changing the schema or
history; rename or remove the conflicting procedure before retrying. Keep the drop and re-add of an identity primary key in the same migration direction so the
runner can preserve its `AUTO_INCREMENT` property.

The MySQL database provider owns the framework-authored SQL for history-table discovery, procedure collision checks, and setup and cleanup of those temporary
procedures. EF generates migration commands; application SQL supplied through `Schema.NativeBuilder` remains an explicit escape hatch. The framework owns
history rows and migration ordering, not the database provider. Duplicate history-table creation is handled as an existing table and logged once at warning
level.

Test-only SQL is separate from those production provider exceptions. Tests query the database independently rather than through `IDatabaseProvider`:

- Isolated database creation and cleanup: `tests/LaraSharp.Tests/TestSupport/MySqlTestDatabase.cs`.
- Live schema, constraint, index, procedure, and process-list observations: `tests/LaraSharp.Tests/Database/DatabaseConfigurationTests.cs`,
  `tests/LaraSharp.Tests/Database/ExampleMigrationIntegrationTests.cs`, `tests/LaraSharp.Tests/Database/MigrationRunnerTests.cs`,
  `tests/LaraSharp.Tests/Database/MySqlMigrationIntegrationTests.cs`, and `tests/LaraSharp.Tests/Database/StartupMigrationTests.cs`.
- Procedure collision setup and invocation, triggers, sleeping commands, killed connections, and invalid SQL used to inject failures:
  `tests/LaraSharp.Tests/Database/MigrationRunnerTests.cs`, `tests/LaraSharp.Tests/Database/MySqlMigrationIntegrationTests.cs`,
  `tests/LaraSharp.Tests/Database/ExampleMigrationIntegrationTests.cs`, `tests/LaraSharp.Tests/Database/PackageMetadataProofTests.cs`,
  `tests/LaraSharp.Tests/Database/SharedMigrationProofTests.cs`, and `tests/LaraSharp.Tests/Database/StartupMigrationTests.cs`.
- Historical or otherwise unmapped schemas and data, independent migration-history observations, rollback-stage rows, identity and invisible-column checks, and
  case-sensitive collation assertions: `tests/LaraSharp.Tests/Database/ExampleMigrationIntegrationTests.cs`,
  `tests/LaraSharp.Tests/Database/MigrationRunnerTests.cs`, `tests/LaraSharp.Tests/Database/PackageMetadataProofTests.cs`,
  `tests/LaraSharp.Tests/Database/SharedMigrationProofTests.cs`, and `tests/LaraSharp.Tests/Database/StartupMigrationTests.cs`.

`WithDatabase` registers `MySqlDatabaseProvider` as the scoped `IDatabaseProvider` default. Register a scoped implementation before `WithDatabase`, or replace
the default afterward:

```csharp
using LaraSharp.Database.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

builder.NativeBuilder.Services.AddScoped<IDatabaseProvider, MyDatabaseProvider>();
builder.WithDatabase<AppDbContext>(configure);
// Alternatively, after WithDatabase:
builder.NativeBuilder.Services.Replace(ServiceDescriptor.Scoped<IDatabaseProvider, MyDatabaseProvider>());
```

A consumer provider implements history-table discovery and creation, migration preflight, and operation execution, including its provider's cleanup and
cancellation behavior. Its `EfProviderName` must match the configured EF provider. The host has one configured database and one bound framework database
provider; there is no automatic provider discovery. The two-argument `MigrationRunner` constructor selects the built-in MySQL provider; the three-argument
constructor accepts an explicit provider. Native EF migrations do not require an `IDatabaseProvider`.

`Schema.Create` builds a table, and `Schema.Drop` drops it. A blueprint provides `Int`, `Long`, `String`, and `DateTime` columns, required by default. `String`
defaults to a maximum length of 255. Columns support `Nullable()`, `Unique()`, and `Annotation(name, value)`. `Id()` creates a generated signed 64-bit primary
key named `id`, marked with `SchemaAnnotations.GeneratedIdentity` (`LaraSharp:GeneratedIdentity`, Boolean `true`). A framework database provider translates this
intent for history and user tables without overwriting native annotations. `Schema.Create` also applies native SQLite or MySQL identity annotations for native
EF migrations; other providers receive the marker unchanged. `Timestamps()` adds nullable `created_at` and `updated_at` `DateTime` columns without server
defaults. Store timestamps in UTC consistently: MySQL cannot preserve a `DateTimeOffset`'s original offset in one column. Timestamp precision depends on the
database provider and column configuration. MySQL `DATETIME` supports up to six fractional-second digits, so it cannot preserve all seven digits of .NET tick
precision; choose and test the column precision. The MySQL integration tests verify generated IDs, keys, indexes, nullability, timestamp defaults, repeated
application, rollback, and partial-DDL failure. Use the native builder or operation access for provider-specific details. Unique indexes default to
`IX_<table>_<column>`, and primary keys to `PK_<table>`.

`Schema.Table` appends existing-table operations in declaration order. It supports column rename and drop, indexes, primary keys, unique constraints, and
foreign keys with explicit names and columns. `Schema.Rename` renames a table. Use `NativeBuilder` for other EF operations and provider annotations. Pass
`actions: (ReferentialAction.Cascade, ReferentialAction.SetNull)` to `ForeignKey` to set its update and delete actions; both default to `NoAction`. Native EF
SQLite migrations remain available outside the runner. SQLite rebuilds some tables for constraint changes and needs the appropriate generated target models in
both directions. Provider-specific operations may fail; failures are not silently skipped.

The former migration-only metadata attributes, their enums, and `IGeneratedMigration` have been removed; use EF's native metadata instead.
`LaraSharp.Database.Models.ModelKeyType` declares `Integer` and `Guid` key kinds.

### Entity Framework models

When `WithDatabase` has no explicit options callback, the framework reads `ConnectionStrings:DefaultConnection` and `Database:Provider` from the native ASP.NET
Core configuration. The provider defaults to `sqlite`; set it to `mysql` for Pomelo MySQL. MySQL uses `Database:MySqlServerVersion`, defaulting to `8.0.0`. For
environment variables, use `ConnectionStrings__DefaultConnection`, `Database__Provider`, and `Database__MySqlServerVersion`. A caller may supply
`defaultConnectionString` as a SQLite fallback when no connection string is configured. An explicit options callback overrides these settings.

Select generated model registries when configuring the context. Each registry contains the concrete `Model` types generated for its assembly. Installing a
package doesn't select its models; add its registry explicitly.

```csharp
using Microsoft.EntityFrameworkCore;
using MyApplication.Generated;

builder.WithDatabase<AppDbContext>(
    options => options.UseSqlite(connectionString),
    models: models => models.AddRegistry<Models>());
```

Call `AddRegistry` for each application or package registry needed by the context. Repeated selection of the same registry has no effect. Selection freezes when
`WithDatabase` returns. Selected models are added before the context's `OnModelCreating` method, so the context can override their EF configuration. EF model
caching distinguishes registry selections, the `WithAuthentication` user type, API token and RBAC registration, and design-time models. Configure custom
`IModelCacheKeyFactory` replacements in the `WithDatabase` options callback; their keys are preserved alongside registry identity. `WithDatabase` does not
support `UseInternalServiceProvider` because its model services must be registered in EF's internal provider. Use the same registry selection at runtime and
design time. Native EF migration sets and snapshots remain separate from the runner.

### Service providers

Explicitly select application and package providers with `builder.WithProvider<TProvider>()`. Installing a package alone does not register it; automatic
discovery is not implemented. A provider derives from `LaraSharp.Foundation.ServiceProvider` and overrides `Register(ApplicationBuilder builder)` and optionally
`Boot(Application app)`. Registration runs immediately, sees configuration at that point, and may use `NativeBuilder.Services` without building another
container. Register packages first and application overrides afterward. Native DI selects the last single registration and preserves registration order for
enumeration. Package providers can call `builder.WithRoutes<T>()` during `Register` to contribute route definitions and their generated service registry.

Use `builder.AddSingleton<TService, TImplementation>()`, `AddScoped<TService, TImplementation>()`, and `AddTransient<TService, TImplementation>()` for fluent
service bindings. Use the single-type forms, such as `builder.AddSingleton<TService>()`, to register a concrete service as itself with any of the three
lifetimes. These methods retain native DI lifetime, validation, ordering, and disposal behavior. Use `NativeBuilder.Services` for other registrations, including
factories, instances, and keyed services.

After generated registries and native host build succeed, providers boot synchronously in selection order before route mapping. Nested selection retains
call-entry order. Boot may resolve singletons; create and dispose a scope for scoped services. Providers must not start the host during boot and own their
external effects. The builder owns provider instances but rejects disposable providers; native DI owns disposable services. Each builder is independent and must
be used sequentially. Duplicate provider selection and disposable provider types are rejected before construction. A constructor or registration failure poisons
the builder; discard it and retry with a fresh builder. Earlier side effects are not rolled back. Boot or route mapping failure disposes the host, preserving
both failures if disposal fails. Once build starts, the builder cannot build or select another provider.

### Application lifecycle

Await `builder.BuildAsync()` to build the LaraSharp wrapper. This replaces `Build()` and is a source and binary breaking change. The wrapper implements only
`IAsyncDisposable`: replace `using` and `Dispose()` with `await using` and `DisposeAsync()`. This lets DI asynchronously dispose services, including when
provider boot or route mapping fails.

```csharp
var builder = Application.Configure(args);
await using var app = await builder.BuildAsync();
var nativeApp = app.NativeApp;
```

Pass `ApplicationOptions` to set native host settings before creating the builder:

```csharp
using LaraSharp.Foundation;

var options = new ApplicationOptions(args)
{
    ApplicationName = "MyApplication",
    EnvironmentName = "Development",
    ContentRootPath = "/path/to/app",
    WebRootPath = "/path/to/app/wwwroot"
};
var builder = Application.Configure(options);
```

Options snapshot their arguments. `Args` contains the raw command line, and unset host settings use native defaults. `ApplicationName` controls native MVC
application-part discovery when the entry assembly differs from the application assembly; set it before registering MVC services. Explicit settings determine
the native host environment when they conflict with host arguments. Native application configuration can still contain conflicting command-line values.

Use `app.NativeApp` for native ASP.NET Core APIs. When calling `app.RunAsync()`, the native run loop owns disposal after it starts, including when startup
fails. If synchronous URL setup fails before the run loop starts, the caller owns disposal and must await `app.DisposeAsync()`. When not running the
application, the caller owns the wrapper as shown above. Build failures after host creation await host disposal; if disposal also fails, an `AggregateException`
contains the operation error first and disposal error second.

Route definitions receive a `Router` and map handlers with `Get`, `Post`, `Put`, `Patch`, `Delete`, `Options`, `Query`, `Match`, or `Any`. These methods return
`RouteHandlerBuilder`. `Group("/api")`, `Router.Group(Action<Router>)`, and `PendingRouteGroup.Group(Action<Router>)` return `RouteGroupBuilder`. Use native
`MapGroup`, `MapGet`, `WithName`, authorization conventions, and endpoint filters on those builders. `Match` forwards its method list to `MapMethods`, and `Any`
forwards to `Map`.

ASP.NET Core owns matching, method semantics, binding, service resolution, middleware, and request error reporting. `app.Routes` and unprefixed route
definitions share one root router. Use `routes.Prefix("/api").WithMiddleware<T>().Group(api => { ... })` to map member endpoints and nested groups with an
inherited stack. Use `WithRoutes<ApiRoutes>(prefix: "/api")` to mount one definition under a native group. The prefix defaults to `""`; direct DI registrations
remain unprefixed. It is explicit startup configuration, not hot-reloaded, and does not imply API middleware, statelessness, or authentication. The callback
executes synchronously. Group middleware runs only on selected member endpoints, not same-prefix nonmembers, 404s, or 405s. Migrate prefix-wide groups by moving
their endpoints inside the callback; configure native host middleware on `app.NativeApp` when it must run for other requests.

Endpoint middleware wraps the native request delegate and result execution. Declarations run outer group, inner group, then route, in registration order. Group
and route replacements run in that order and replace each matching type in place; a missing type adds nothing. Exclusions then remove every matching resulting
type, including route-local entries. Neither operation changes native host middleware. Native authorization can run before endpoint middleware; don't rely on
endpoint middleware to establish identity for native authorization. The `LS002` analyzer warns about repeated types within a fluent chain or consecutive calls
on the same local group or route variable. It cannot determine duplicates across arbitrary control flow or method calls. Configure and map MVC independently;
the library does not alter its application model. Native endpoints, host constraints, fallbacks, and `LinkGenerator` remain available without a
LaraSharp-specific layer.

The framework package delivers a C# source generator as an analyzer. It emits an assembly registry for accessible concrete `IMiddleware` implementations and
classes marked `[LaraSharp.Http.Controller]`; both receive scoped concrete registrations. `BuildAsync()` invokes the registry once for each distinct assembly
containing a `WithRoutes<T>()` definition, before building the native host. This explicit assembly boundary avoids assembly graph scanning and process-wide
state. An assembly without a registry contributes nothing. An assembly without a selected route definition needs explicit registrations, as do conventional
middleware and arbitrary services. The marker supports minimal-API service binding; it does not configure MVC or prevent native MVC controller discovery.

Existing unkeyed concrete DI registrations win, including factories, instances, and other lifetimes. An interface-only or keyed registration does not replace
the unkeyed concrete default. Register constructor dependencies normally. Registry failures propagate before host creation; discard the builder after a failure,
because earlier registries may have changed its service collection. Native DI owns activation and reports missing dependencies.

This does not provide typed controller-expression routes, domain-label capture, or name prefixes. Use native handlers with request-scoped controller injection,
explicitly registered services, host constraints, endpoint filters, and host middleware. Host constraints do not authorize tenants. Mapping failures dispose the
host; if disposal also fails, both errors remain visible.

## Running and testing

Run the [example app](../LaraSharp.ExampleApp/README.md) to exercise the library. Use the [root build and test commands](../../README.md#contributing) with
Docker or a disposable MySQL server. The migration tests create and drop databases.

See [agent guidance](AGENTS.md) for the host boundary and implementation invariants.

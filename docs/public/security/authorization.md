---
slug: /authorization
---

# Authorization

- [Require a Permission](#require-a-permission)
- [Give a Reader Access](#give-a-reader-access)
- [Check a Specific Widget](#check-a-specific-widget)

Suppose only inventory readers may view widgets, and even readers should see only widgets in stock. Use a **permission** to control access to the route and
a **policy** to decide whether to show a particular widget.

Start with an empty development database, then [create an account and sign in to the example app](./authentication.md).
Visit [the first widget](http://localhost:5180/api/widgets/1). Your new account has no roles, so the app returns `403` before looking up the widget.

## Require a Permission

In `src/LaraSharp.ExampleApp/Program.cs`, the app calls `WithRBAC()` after `WithAuthentication()` to enable role-based access control. It mounts
`WithRoutes<WidgetRoutes>(prefix: "/api")`. Open `Routes/WidgetRoutes.cs` to see the rule in `Map`:

```csharp
routes.Get("/widgets/{id:long}", ShowAsync)
    .RequireApiAuth()
    .RequirePermission("widgets.view");
```

The file imports `LaraSharp.Routing` and `LaraSharp.Auth`. `RequireApiAuth()` returns `401` for guests. `RequirePermission` checks whether the signed-in user
or service account has `widgets.view` through an assigned role. If the client uses a bearer token, the token must also allow `widgets.view`.

## Give a Reader Access

A role groups permissions. Let's create a `reader` role, give it `widgets.view`, and assign it to your development account. We'll also add two widgets so you
can try the policy.

Stop the app. Add these imports to `Program.cs` alongside the existing `LaraSharp.ExampleApp.Database` import:

```csharp
using LaraSharp.Auth;
using LaraSharp.Auth.RBAC;
using LaraSharp.ExampleApp.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
```

For this one-time setup, insert the following block between `var app = await builder.BuildAsync();` and `await app.RunAsync();`. Use the email you signed in
with. Run this only against the local database you initialized above.

```csharp
if (app.NativeApp.Environment.IsDevelopment())
{
    await using var scope = app.NativeApp.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    var users = services.GetRequiredService<UserManager<User>>();
    var user = await users.FindByEmailAsync("alex@example.com")
        ?? throw new InvalidOperationException("Create the development account first.");

    var access = services.GetRequiredService<IRBAC>();
    await access.ForRole("reader").GivePermissionAsync("widgets.view");
    await access.For(user).AssignRoleAsync("reader");

    var database = services.GetRequiredService<ExampleDbContext>();
    var available = new Widget { Name = "Available", Quantity = 3 };
    var soldOut = new Widget { Name = "Sold out", Quantity = 0 };
    database.AddRange(available, soldOut);
    await database.SaveChangesAsync();

    Console.WriteLine($"In stock: /api/widgets/{available.Id}");
    Console.WriteLine($"Sold out: /api/widgets/{soldOut.Id}");
}
```

Start the app from the repository root:

```sh
dotnet run --project src/LaraSharp.ExampleApp
```

Open the two paths printed in your terminal under `http://localhost:5180` in the signed-in browser. The first returns JSON with the widget's ID, name, and
quantity. The second returns `404`. Remove the temporary block and its imports before restarting. The assignments and widgets persist, and widget names
must be unique.

## Check a Specific Widget

Once the route grants access, `ShowAsync` loads the widget and returns `404` if it's missing. For an existing widget, the handler asks the **gate** to
evaluate the view action for the current identity. It receives `IGate gate` from `LaraSharp.Auth.Access` and calls:

```csharp
await gate.AuthorizeAsync(Ability.View, widget);
```

LaraSharp discovers `Policies/WidgetPolicy.cs` for the `Widget` model. The policy accepts `IPrincipalIdentity` so the same stock rule applies to users and
service accounts:

```csharp
using LaraSharp.Auth;
using LaraSharp.Auth.Access;
using LaraSharp.ExampleApp.Models;

namespace LaraSharp.ExampleApp.Policies;

public sealed class WidgetPolicy : Policy<IPrincipalIdentity, Widget>
{
    public AuthorizationResponse ViewAsync(IPrincipalIdentity identity, Widget widget)
        => widget.Quantity > 0
            ? AuthorizationResponse.Allow()
            : AuthorizationResponse.DenyAsNotFound();
}
```

`DenyAsNotFound()` gives sold-out and missing widgets the same `404` response. Use `await gate.AllowsAsync(Ability.View, widget)` when you need a Boolean,
such as when deciding whether to show a link. Keep `AuthorizeAsync` in the handler so a direct request still enforces the policy.

To try the same route from a client, follow the [API token guide](./api-tokens.md). Its `profile:read` token receives `403` on the widget route even when
the owner has the `reader` role. Issue a token with `widgets.view` to let that client read available widgets.

---
slug: /authentication
---

# Authentication

- [Running the Example Application](#running-the-example-application)
- [Create a Development Account](#create-a-development-account)
- [Protect a Group of Routes](#protect-a-group-of-routes)
- [Sign in and Return to the Requested Page](#sign-in-and-return-to-the-requested-page)
- [Read the Current User and Sign out](#read-the-current-user-and-sign-out)
- [API Tokens](./api-tokens.md)

To let visitors return to their profile without typing a password on every request, sign them in with a cookie. The example app includes a sign-in form,
a protected profile, and a sign-out button. To follow along, install the [.NET 11 SDK](../getting-started/installation.md) and create an empty MySQL
database named `larasharp_example`. Use a local account that can create tables. Stop any server listening on port 5180.

## Running the Example Application

The security guides use the complete example application that ships in the LaraSharp repository. To get a copy, run:

```sh
git clone https://github.com/onairmarc/larasharp.git
cd larasharp
```

## Create a Development Account

Create `src/LaraSharp.ExampleApp/appsettings.Development.json` with the following settings. Replace the database credentials and choose a development
password of at least six characters that includes uppercase and lowercase letters, a digit, and a symbol. Keep this file out of version control.

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=localhost;Database=larasharp_example;User ID=example;Password=your-database-password"
  },
  "DevelopmentUser": {
    "Enabled": true,
    "Email": "alex@example.com",
    "Password": "<your local password>"
  }
}
```

From the repository root, start the app:

```sh
dotnet run --project src/LaraSharp.ExampleApp
```

The Development profile runs the account seeder after migrations. Once the app starts, remove `DevelopmentUser` from the file to clear the plaintext password.
The account stays in the database. If the email already exists, the seeder leaves its password unchanged.

Open [your profile](http://localhost:5180/profile). The app redirects you to `/login`. Enter your email and password, then select **Sign in**. You should see
**Signed in as alex@example.com**. Select **Remember me** when you want the cookie to persist after you close the browser.

## Protect a Group of Routes

In `src/LaraSharp.ExampleApp/Program.cs`, `WithAuthentication(options => options.LoginPath = "/login")` sets the sign-in path.
`WithRoutes<AccountRoutes>()` registers the handlers. The app already includes both calls.

Open `Routes/AccountRoutes.cs` in the example app. The file imports `LaraSharp.Auth` and `LaraSharp.Routing`. Its `Map` method groups routes by who can use them:

```csharp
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

While signed in, visit [the login page](http://localhost:5180/login). `Guest()` sends you to `/`. For the reverse case, `RequireAuthorization()` sends a guest
to the login page with the original destination in `ReturnUrl`.

## Sign in and Return to the Requested Page

LaraSharp injects `Auth<User>` into `LoginAsync`. Once the handler reads the form, it passes the email, password, and **Remember me** choice to `AttemptAsync`:

```csharp
var result = await auth.AttemptAsync(email, password, remember);

if (!result.Succeeded)
{
    var failure = new AccountViews.FailedLogin(email, remember);
    return AccountViews.SignInForm(antiforgery.GetAndStoreTokens(context), returnUrl, failure);
}

return Results.LocalRedirect(RedirectHttpResult.IsLocalUrl(returnUrl) ? returnUrl : "/profile");
```

`AttemptAsync` checks the password and signs the user in on success. The handler checks that the destination is local before redirecting. On failure, the form
keeps the email and checkbox selection and clears the password. The handler uses `LaraSharp.ExampleApp.Views`, `Microsoft.AspNetCore.Antiforgery`, and
`Microsoft.AspNetCore.Http.HttpResults`.

## Read the Current User and Sign out

`ProfileAsync` calls `await auth.UserAsync()` to load the user. If the account no longer exists, the handler calls `await auth.LogoutAsync()` and redirects
to `/login`. Otherwise, `Views/AccountViews.cs` displays the email and a **Sign out** form.

Both forms include a hidden token for [CSRF protection](../basics/csrf.md). If a form returns `400` after you switch accounts in another tab,
reload the page to get a token for the current identity.

Open [the current user endpoint](http://localhost:5180/api/user) in the same browser. You'll see your ID and email. Select **Sign out** on your profile, then
reload the endpoint. It returns `401` because the API requires authentication. To call it from a separate client, [issue an API token](./api-tokens.md).

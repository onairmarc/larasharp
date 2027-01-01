---
slug: /api-tokens
displayed_sidebar: docs
---

# API Tokens

- [Try a Token](#try-a-token)
- [Issue a Token](#issue-a-token)
- [Protect an API Endpoint](#protect-an-api-endpoint)
- [Revoke a Token](#revoke-a-token)

Give a command-line client access to a user's profile without sharing the user's password. The example app issues a personal access token with one ability,
`profile:read`. An ability names an action the token may perform.

[Sign in to the example app](./authentication.md). For requests from the app's own
pages, you can keep using the browser session. Use a token when a separate client needs its own credential.

## Try a Token

Open [your profile](http://localhost:5180/profile) and run this in the browser console. The first two requests use your session to get an antiforgery token
and issue a personal access token. The remaining requests omit cookies so you can see exactly when the new credential works.

```js
await (async () => {
  const { token: csrf } = await (await fetch("/csrf-token")).json();
  const issued = await fetch("/tokens", {
    method: "POST",
    headers: { RequestVerificationToken: csrf },
  });
  if (!issued.ok) throw new Error(`Token request failed: ${issued.status}`);

  const { token } = await issued.json();
  const client = { credentials: "omit", headers: { Authorization: `Bearer ${token}` } };
  try {
    const profile = await fetch("/api/user", client);
    console.log(profile.status, await profile.json());
  } finally {
    const revoked = await fetch("/api/token", { ...client, method: "DELETE" });
    console.log(revoked.status);
  }
  console.log((await fetch("/api/user", client)).status);
})();
```

Expect `200` with your ID and email, `204` after revocation, and `401` when you reuse the revoked token. Your browser remains signed in. Likewise, signing out
of the browser leaves issued tokens valid until they expire or you revoke them.

If `POST /tokens` returns `401`, sign in again. For `400`, fetch a fresh antiforgery token after signing in and send it in `RequestVerificationToken`.

## Issue a Token

In `src/LaraSharp.ExampleApp/Program.cs`, the app calls `WithApiTokens()` after `WithAuthentication()` and registers `WithRoutes<TokenRoutes>()`.
Open `Routes/TokenRoutes.cs`. With `LaraSharp.Auth` and `LaraSharp.Routing` imported, `Map` protects the two operations separately:

```csharp
routes.Post("/tokens", IssueAsync).RequireAuthorization().DisableCookieRedirect();
routes.Delete("/api/token", RevokeAsync).RequireApiToken();
```

`IssueAsync` loads the signed-in user through `Auth<User>` and receives `ApiTokens<User>` as a handler parameter. To limit new tokens to one hour, replace
its `CreateTokenAsync` call with:

```csharp
var token = await tokens.CreateTokenAsync(
    user,
    "Profile client",
    abilities: ["profile:read"],
    expiresAt: DateTimeOffset.UtcNow.AddHours(1),
    cancellationToken: context.RequestAborted);
```

The example's original settings have no expiration. Omitting `abilities` grants all abilities. An empty list grants none. Save any pending database changes
before issuing a token.

Return `token.PlainTextToken` only at creation. LaraSharp stores a hash of the credential. The example sets `Cache-Control: no-store` on the response.
Keep the token out of logs and URLs, and use HTTPS outside local development.

## Protect an API Endpoint

In `Routes/Api.cs`, `ApiRoutes` uses the `/api` prefix registered in `Program.cs`. The following line protects `GET /api/user`:

```csharp
api.Get("/user", CurrentUserAsync).RequireApiAuth().RequireUser().RequireAbilities("profile:read");
```

`RequireApiAuth()` tries a trusted browser session first, then a bearer token. `RequireUser()` excludes service accounts. `RequireAbilities` checks the bearer
token for every listed ability. A human user's token without `profile:read` receives `403`. First-party sessions pass the ability check, which is why the
console example omits cookies. To check the owner's permissions too, see [authorization](./authorization.md).

## Revoke a Token

`RequireApiToken()` on `DELETE /api/token` requires a bearer credential even when a session cookie is present. `RevokeAsync` calls
`await tokens.RevokeCurrentTokenAsync(cancellationToken)` to delete the token used for that request.

If a client loses its credential, use `GetTokensAsync(user)` in a trusted account management handler to list the user's token records. Call
`RevokeTokenAsync(user, id)` with the selected record's ID, or `RevokeAllTokensAsync(user)` to disconnect all of that user's token clients.

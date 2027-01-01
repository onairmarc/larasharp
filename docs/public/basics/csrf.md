---
slug: /csrf
---

# CSRF Protection

- [Preventing CSRF Requests](#preventing-csrf-requests)
- [Sending the Token in a Header](#sending-the-token-in-a-header)

## Preventing CSRF Requests

A browser can send a signed-in user's cookies with a request triggered by another site. To prevent cross-site request forgery (CSRF), LaraSharp checks for
an antiforgery token on requests that change state when you enable `WithAuthentication()`.

In the [example application's login form](../security/authentication.md), `Routes/AccountRoutes.cs` requests an `IAntiforgery` instance from
`Microsoft.AspNetCore.Antiforgery`. The handler calls `antiforgery.GetAndStoreTokens(context)` to set a cookie and get the matching request token.
`Views/AccountViews.cs` puts the request token in a hidden input using the returned `FormFieldName` and `RequestToken`.

Open `/login` while signed out and inspect the form. Remove the hidden antiforgery input in your browser's developer tools and submit the form.
You'll receive `400 Bad Request`. Reload the page to get a fresh token.

## Sending the Token in a Header

For JavaScript requests, send the token in `RequestVerificationToken`. After signing in, open `/profile` and run this in the browser console.
This example **signs you out**:

```js
const { token } = await (await fetch("/csrf-token")).json();
await fetch("/logout", {
  method: "POST",
  headers: { RequestVerificationToken: token },
});
```

Refresh `/profile`. The application redirects you to `/login`. The example app defines `/csrf-token` itself. Fetch a new token whenever the signed-in
identity changes.

LaraSharp skips `GET`, `HEAD`, and `OPTIONS` requests. For other methods, an authenticated [bearer token](../security/api-tokens.md) skips the default
check unless the endpoint explicitly requires antiforgery validation. A cookie-authenticated API request still needs the token.

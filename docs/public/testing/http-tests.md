---
slug: /http-tests
---

# HTTP Tests

- [Making Requests](#making-requests)
- [Testing Authenticated Requests](#testing-authenticated-requests)

## Making Requests

Let's check that the [book controller](../basics/controllers.md) returns the right book and rejects a missing one. Start the Bookshop server on port 5180.
Create `CheckBooks.cs` **beside** the `Bookshop` directory so the web project won't compile the test as another entry point:

```csharp
using System.Net;
using System.Text.Json;

using var client = new HttpClient { BaseAddress = new Uri("http://localhost:5180") };
using var response = JsonDocument.Parse(await client.GetStringAsync("/books/42"));
var book = response.RootElement;
if (book.GetProperty("id").GetInt32() != 42 || book.GetProperty("title").GetString() != "Persuasion")
{
    throw new Exception($"Unexpected book: {book}");
}

using var missing = await client.GetAsync("/books/7");
if (missing.StatusCode != HttpStatusCode.NotFound)
{
    throw new Exception($"Expected 404, received {missing.StatusCode}");
}

Console.WriteLine("Both book requests passed.");

```

Run `dotnet run --file CheckBooks.cs` from the directory containing the file. You'll see `Both book requests passed.` Change the expected title to
`Emma` and run it again to see the test fail with the actual book.

## Testing Authenticated Requests

When a test only needs to check what an authenticated user can do, use `ActingAsAsync` to set the identity and token abilities on a test request.
Start with a host configured with `WithAuthentication()` and `WithApiTokens()` and a user from your test database.

Add this helper to your test project, which needs references to LaraSharp and the ASP.NET Core shared framework:

```csharp
using LaraSharp.Auth;
using LaraSharp.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

public static class ProfileTests
{
    public static async Task CheckReadOnlyAsync(IServiceProvider services, User user)
    {
        await using var scope = services.CreateAsyncScope();
        var request = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        await request.ActingAsAsync(user, "profile:read");

        var auth = request.RequestServices.GetRequiredService<Auth<User>>();
        if (!auth.TokenCan("profile:read") || auth.TokenCan("profile:write"))
        {
            throw new Exception("Expected read-only profile access.");
        }
    }
}
```

Call `await ProfileTests.CheckReadOnlyAsync(app.NativeApp.Services, user);` from your test. The helper returns without an exception when only the read
ability is present. It creates no persistent credential. To test issuing, sending, and revoking a real token, follow the
[API token example](../security/api-tokens.md).

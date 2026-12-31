using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LaraSharp.Auth;
using LaraSharp.ExampleApp.Providers;
using LaraSharp.ExampleApp.Routes;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests;

public sealed class ExampleAppAuthTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApiUser_WebLogin_ReturnsCurrentUserUntilLogout(bool remember)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder
            .WithProvider<ExampleServiceProvider>()
            .WithRoutes<AccountRoutes>()
            .WithRoutes<ApiRoutes>(prefix: "/api"));
        using var guest = await host.SendAsync("/api/user");
        Assert.Equal(HttpStatusCode.Unauthorized, guest.StatusCode);

        using var login = await host.LoginViaFormAsync(remember: remember);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        BrowserAuthHost.AssertLoginCookie(login, remember);
        using var response = await host.SendAsync("/api/user");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal(1L, user.GetProperty("id").GetInt64());
        Assert.Equal(BrowserAuthHost.Email, user.GetProperty("email").GetString());
        Assert.Equal(2, user.GetPropertyCount());

        using var logout = await host.SendAsync("/logout", HttpMethod.Post);
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        using var after = await host.SendAsync("/api/user");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task ApiUser_ValidBearerWithoutProfileRead_ReturnsForbidden()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder
            .WithApiTokens()
            .WithProvider<ExampleServiceProvider>()
            .WithRoutes<ApiRoutes>(prefix: "/api"));
        await using var scope = host.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByEmailAsync(BrowserAuthHost.Email);
        Assert.NotNull(user);
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var issued = await tokens.CreateTokenAsync(user, "Limited client", ["profile:write"], cancellationToken: TestContext.Current.CancellationToken);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/user");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", issued.PlainTextToken);
        using var response = await host.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.BadRequest)]
    [InlineData(true, HttpStatusCode.OK)]
    public async Task ApiWrite_SignedInWithCookie_RequiresCsrfHeader(bool includeToken, HttpStatusCode expected)
    {
        await using var host = await BrowserAuthHost.StartWithAccountRoutesAsync();
        using var login = await host.LoginAsync();
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/messages")
        {
            Content = JsonContent.Create(new BrowserAuthHost.Message("Hello"))
        };

        if (includeToken)
        {
            using var csrf = await host.SendAsync("/csrf-token");
            var payload = await csrf.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
            request.Headers.Add("RequestVerificationToken", payload.GetProperty("token").GetString());
        }

        using var response = await host.SendAsync(request);
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task ExampleLogin_WrongPassword_RedisplaysOnlySafeFormValues()
    {
        await using var host = await BrowserAuthHost.StartWithAccountRoutesAsync();
        const string password = "incorrect-password";

        using var login = await host.LoginViaFormAsync(remember: true, returnUrl: "/private", password: password);
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);

        var html = await login.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("role=\"alert\"", html);
        Assert.Contains(BrowserAuthHost.Email, html);
        Assert.Contains("value=\"/private\"", html);
        Assert.Contains("checked", html);
        Assert.DoesNotContain(password, html);

        using var account = await host.SendAsync("/api");
        Assert.Equal(HttpStatusCode.Unauthorized, account.StatusCode);
    }

    [Fact]
    public async Task ExampleLogin_SignedInPost_RedirectsBeforeReadingForm()
    {
        await using var host = await BrowserAuthHost.StartWithAccountRoutesAsync();
        using var login = await host.LoginAsync();
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var response = await host.SendAsync("/login", HttpMethod.Post);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task ExampleLogin_NonFormPostWithValidCsrfToken_RejectsRequestAndLeavesGuestSignedOut()
    {
        await using var host = await BrowserAuthHost.StartWithAccountRoutesAsync();

        using var login = await host.SendAsync("/login", HttpMethod.Post);
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);

        using var account = await host.SendAsync("/api");
        Assert.Equal(HttpStatusCode.Unauthorized, account.StatusCode);
    }

    [Theory]
    [InlineData("/private?tab=1", "/private?tab=1")]
    [InlineData("//external.example", "/profile")]
    public async Task ExampleLogin_ValidForm_RedirectsLocallyAndShowsProfile(string intended, string expected)
    {
        await using var host = await BrowserAuthHost.StartWithAccountRoutesAsync();
        using var login = await host.LoginViaFormAsync(returnUrl: intended);
        Assert.Equal(expected, login.Headers.Location?.OriginalString);
        using var guest = await host.SendAsync("/login");
        Assert.Equal("/", guest.Headers.Location?.OriginalString);
        using var profile = await host.SendAsync("/profile");
        var profileHtml = await profile.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains(BrowserAuthHost.Email, profileHtml);
        using var invalid = await host.SendAsync("/logout", HttpMethod.Post, csrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var logout = await host.PostFormAsync("/logout", profileHtml, []);
        Assert.Equal("/", logout.Headers.Location?.OriginalString);
        using var after = await host.SendAsync("/api");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }
}

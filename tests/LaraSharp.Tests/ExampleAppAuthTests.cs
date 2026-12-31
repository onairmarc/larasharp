using System.Net;
using LaraSharp.ExampleApp.Routes;
using LaraSharp.Tests.TestSupport;
using Xunit;

namespace LaraSharp.Tests;

public sealed class ExampleAppAuthTests
{
    [Fact]
    public async Task ExampleLogin_NonFormPostWithValidCsrfToken_RejectsRequestAndLeavesGuestSignedOut()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithRoutes<AccountRoutes>());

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
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithRoutes<AccountRoutes>());
        using var page = await host.SendAsync("/login");
        var html = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var login = await host.PostFormAsync("/login", html, new Dictionary<string, string>
        {
            ["email"] = BrowserAuthHost.Email,
            ["password"] = BrowserAuthHost.Password,
            ["ReturnUrl"] = intended
        });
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

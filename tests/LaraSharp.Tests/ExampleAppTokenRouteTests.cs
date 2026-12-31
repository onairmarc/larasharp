using System.Net;
using LaraSharp.Auth;
using LaraSharp.ExampleApp.Routes;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests;

public sealed class ExampleAppTokenRouteTests
{
    [Theory]
    [InlineData(false, true, HttpStatusCode.Unauthorized)]
    [InlineData(true, false, HttpStatusCode.BadRequest)]
    public async Task Issue_MissingSessionOrCsrf_RejectsWithoutCreatingToken(bool signedIn, bool includeCsrf, HttpStatusCode expected)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRoutes<TokenRoutes>());

        if (signedIn)
        {
            using var login = await host.LoginAsync();
            login.EnsureSuccessStatusCode();
        }

        using var response = await host.SendAsync("/tokens", HttpMethod.Post, csrf: includeCsrf);
        Assert.Equal(expected, response.StatusCode);

        await using var scope = host.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByEmailAsync(BrowserAuthHost.Email);
        Assert.NotNull(user);
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        Assert.Empty(await tokens.GetTokensAsync(user, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Revoke_CookieOnly_ReturnsUnauthorizedAndPreservesToken()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRoutes<TokenRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        await using var scope = host.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByEmailAsync(BrowserAuthHost.Email);
        Assert.NotNull(user);
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var ct = TestContext.Current.CancellationToken;
        var issued = await tokens.CreateTokenAsync(user, "Client", cancellationToken: ct);

        using var response = await host.SendAsync("/api/token", HttpMethod.Delete);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var saved = Assert.Single(await tokens.GetTokensAsync(user, cancellationToken: ct));
        Assert.Equal(issued.AccessToken.Id, saved.Id);
        Assert.Equal(issued.AccessToken.UpdatedAt, saved.UpdatedAt);
        Assert.Null(saved.LastUsedAt);
    }
}
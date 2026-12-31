using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LaraSharp.Auth;
using LaraSharp.ExampleApp.Providers;
using LaraSharp.ExampleApp.Routes;
using LaraSharp.Routing;
using LaraSharp.Testing;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class ApiAuthenticationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithApiTokens_ReentrantConfiguration_RejectsOperationAndAllowsRetry(bool build)
    {
        var builder = Application.Configure([]).WithDatabase<BrowserAuthHost.Accounts>(_ =>
        {
        }).WithAuth();
        Assert.Throws<InvalidOperationException>(() => builder.WithApiTokens(options =>
        {
            if (build)
            {
                _ = builder.BuildAsync();
            }
            else
            {
                builder.WithApiTokens();
            }
        }));

        builder.WithApiTokens();
    }

    [Fact]
    public void WithApiTokens_RegistrationOrderAndInvalidConfiguration_RejectsWithoutPartialRegistration()
    {
        var builder = Application.Configure([]).WithDatabase<BrowserAuthHost.Accounts>(_ =>
        {
        });
        Assert.Throws<InvalidOperationException>(() => builder.WithApiTokens());
        builder.WithAuth();
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithApiTokens(options => options.Expiration = TimeSpan.Zero));
        Assert.Throws<ArgumentException>(() => builder.WithApiTokens(options => options.StatefulDomains = ["https://example.test"]));
        Assert.Throws<ArgumentException>(() => builder.WithApiTokens(options => options.TokenPrefix = "bad|prefix"));
        builder.WithApiTokens();
        Assert.Throws<InvalidOperationException>(() => builder.WithApiTokens());
    }

    [Fact]
    public async Task RequireAbilities_ApplicationDefaultPolicy_StillRequiresUserPermission()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
        {
            builder.NativeBuilder.Services.AddAuthorization(options =>
                options.DefaultPolicy = new AuthorizationPolicyBuilder().RequireClaim("permission", "manage").Build());
            builder.WithApiTokens().WithRoutes<IdentityRoutes>();
        });
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var denied = await host.SendAsync("/identity/managed");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task ExampleApp_BrowserIssuesToken_ClientUsesAndRevokesIt()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens()
            .WithProvider<ExampleServiceProvider>().WithRoutes<TokenRoutes>().WithRoutes<ApiRoutes>(prefix: "/api"));
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var issue = await host.SendAsync("/tokens", HttpMethod.Post);
        issue.EnsureSuccessStatusCode();
        Assert.True(issue.Headers.CacheControl?.NoStore);
        var json = await issue.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var credential = json.GetProperty("token").GetString()!;
        using var logout = await host.SendAsync("/end", HttpMethod.Post);
        logout.EnsureSuccessStatusCode();

        using var user = await SendAsync(host, "/api/user", credential);
        Assert.Contains(BrowserAuthHost.Email, await user.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var browser = await SendAsync(host, "/private", credential);
        Assert.Equal(HttpStatusCode.Redirect, browser.StatusCode);
        using var revoke = await SendAsync(host, "/api/token", credential, HttpMethod.Delete);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        using var after = await SendAsync(host, "/api/user", credential);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task RequireApiAuth_ConflictingCredentials_SelectsOneIdentityAndProtectsCookieWrites()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRoutes<IdentityRoutes>());
        await using var scope = host.Services.CreateAsyncScope();
        var other = new User { Email = "other@example.com" };
        Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<User>>().CreateAsync(other)).Succeeded);
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var issued = await tokens.CreateTokenAsync(other, "tablet", [], cancellationToken: TestContext.Current.CancellationToken);
        var credential = issued.PlainTextToken;
        using var write = await SendAsync(host, "/identity/write", credential, HttpMethod.Post);
        Assert.Equal(HttpStatusCode.NoContent, write.StatusCode);
        using var explicitlyProtected = await SendAsync(host, "/identity/required", credential, HttpMethod.Post);
        Assert.Equal(HttpStatusCode.BadRequest, explicitlyProtected.StatusCode);
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var session = await SendAsync(host, "/identity", credential);
        Assert.Equal("1::True", await session.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var tokenOnly = await SendAsync(host, "/identity/token", credential);
        Assert.Equal($"{other.Id}:{issued.AccessToken.Id}:False", await tokenOnly.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var invalid = await SendAsync(host, "/identity/token", credential + "x");
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        using var unsafeWrite = await SendAsync(host, "/identity/write", credential, HttpMethod.Post);
        Assert.Equal(HttpStatusCode.BadRequest, unsafeWrite.StatusCode);
    }

    [Fact]
    public async Task ActingAsAsync_TestRequest_UsesSuppliedAbilitiesWithoutPersistingTokens()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens());
        await using var scope = host.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByIdAsync("1");
        Assert.NotNull(user);
        await context.ActingAsAsync(user, "read");
        var auth = scope.ServiceProvider.GetRequiredService<Auth<User>>();
        Assert.Equal(user.Id, auth.Id());
        Assert.True(auth.TokenCan("read"));
        Assert.True(auth.TokenCant("write"));
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ApiTokens<User>>().GetTokensAsync(user,
            cancellationToken: TestContext.Current.CancellationToken));
    }

    private static async Task<HttpResponseMessage> SendAsync(BrowserAuthHost host, string path, string credential, HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);

        return await host.SendAsync(request);
    }

    public sealed class IdentityRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Prefix("/identity").Group(group =>
            {
                group.Get("/", Identity);
                group.Get("/managed", Identity).RequireAbilities("manage");
                group.Get("/token", Identity).RequireApiToken();
                group.Post("/write", () => Results.NoContent());
                group.Post("/required", () => Results.NoContent()).WithMetadata(new RequireAntiforgeryTokenAttribute());
            }).RequireApiAuth();
        }

        private static string Identity(Auth<User> auth)
            => $"{auth.Id()}:{auth.CurrentAccessToken()?.Id}:{auth.TokenCan("read")}";
    }
}
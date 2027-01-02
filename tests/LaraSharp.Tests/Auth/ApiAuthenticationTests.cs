using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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
        }).WithAuthentication();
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
        builder.WithAuthentication();
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithApiTokens(options => options.Expiration = TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithApiTokens(options => options.UsageUpdateInterval = TimeSpan.FromSeconds(-1)));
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

        using var user = await host.SendBearerAsync("/api/user", credential);
        Assert.Contains(BrowserAuthHost.Email, await user.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var browser = await host.SendBearerAsync("/private", credential);
        Assert.Equal(HttpStatusCode.Redirect, browser.StatusCode);
        using var revoke = await host.SendBearerAsync("/api/token", credential, HttpMethod.Delete);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        using var after = await host.SendBearerAsync("/api/user", credential);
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
        using var write = await host.SendBearerAsync("/identity/write", credential, HttpMethod.Post);
        Assert.Equal(HttpStatusCode.NoContent, write.StatusCode);
        using var explicitlyProtected = await host.SendBearerAsync("/identity/required", credential, HttpMethod.Post);
        Assert.Equal(HttpStatusCode.BadRequest, explicitlyProtected.StatusCode);
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var session = await host.SendBearerAsync("/identity", credential);
        Assert.Equal("1::True", await session.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var tokenOnly = await host.SendBearerAsync("/identity/token", credential);
        Assert.Equal($"{other.Id}:{issued.AccessToken.Id}:False", await tokenOnly.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var invalid = await host.SendBearerAsync("/identity/token", credential + "x");
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        using var unsafeWrite = await host.SendBearerAsync("/identity/write", credential, HttpMethod.Post);
        Assert.Equal(HttpStatusCode.BadRequest, unsafeWrite.StatusCode);
    }

    [Fact]
    public async Task RequireApiToken_MixedFactoryIdentities_RejectsElevatedPermission()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
        {
            builder.NativeBuilder.Services.AddScoped<IUserClaimsPrincipalFactory<User>, MixedClaimsFactory>();
            builder.NativeBuilder.Services.AddAuthorization(options =>
                options.DefaultPolicy = new AuthorizationPolicyBuilder().RequireClaim("permission", "manage").Build());
            builder.WithApiTokens().WithRoutes<IdentityRoutes>();
        });
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var owner = new User { Id = 1 };
        var issued = await tokens.CreateTokenAsync(owner, "desktop", ["manage"], cancellationToken: ct);

        using var response = await host.SendBearerAsync("/identity/managed", issued.PlainTextToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(Assert.Single(await tokens.GetTokensAsync(owner, cancellationToken: ct)).LastUsedAt);
    }

    [Fact]
    public async Task RequireApiToken_ServiceAccount_SurvivesCreatorDeletionAndRevokesCurrentCredential()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRoutes<IdentityRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var issued = await host.SendAsync("/identity/issue", HttpMethod.Post);
        issued.EnsureSuccessStatusCode();
        var credential = await issued.Content.ReadAsStringAsync(ct);
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var account = await db.Set<ServiceAccount>().SingleAsync(ct);
        var token = Assert.Single(await tokens.GetTokensAsync(account, cancellationToken: ct));
        Assert.Equal(1L, token.CreatedBy);
        Assert.Null(token.UserId);
        Assert.Equal(account.Id, token.ServiceAccountId);

        using var logout = await host.SendAsync("/end", HttpMethod.Post);
        logout.EnsureSuccessStatusCode();
        Assert.Equal(1, await db.Set<User>().ExecuteDeleteAsync(ct));
        Assert.Null(Assert.Single(await tokens.GetTokensAsync(account, cancellationToken: ct)).CreatedBy);
        using var response = await host.SendBearerAsync("/identity/service", credential);
        Assert.Equal($"{account.Id}:sync:True", await response.Content.ReadAsStringAsync(ct));
        using var revoke = await host.SendBearerAsync("/identity/revoke", credential, HttpMethod.Post);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        using var after = await host.SendBearerAsync("/identity/service", credential);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task RequireApiToken_DisabledAccount_RejectsIssuanceAndUseWithoutRecordingUsage()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRoutes<IdentityRoutes>());
        await using var scope = host.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<ServiceAccounts>();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var account = await accounts.CreateAsync("sync", ct);
        var issued = await tokens.CreateTokenAsync(account, "worker", cancellationToken: ct);
        Assert.Null(issued.AccessToken.CreatedBy);
        Assert.Equal(1, await accounts.SetEnabledAsync(account.Id, false, ct));
        await Assert.ThrowsAsync<ArgumentException>("account", () => tokens.CreateTokenAsync(account, "other", cancellationToken: ct));
        using var denied = await host.SendBearerAsync("/identity/service", issued.PlainTextToken);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.Null(Assert.Single(await tokens.GetTokensAsync(account, cancellationToken: ct)).LastUsedAt);
        Assert.Equal(1, await accounts.SetEnabledAsync(account.Id, true, ct));
        using var enabled = await host.SendBearerAsync("/identity/service", issued.PlainTextToken);
        Assert.Equal($"{account.Id}:sync:True", await enabled.Content.ReadAsStringAsync(ct));
        Assert.Equal(1, await accounts.DeleteAsync(account.Id, ct));
        Assert.Empty(await tokens.GetTokensAsync(account, cancellationToken: ct));
        using var deleted = await host.SendBearerAsync("/identity/service", issued.PlainTextToken);
        Assert.Equal(HttpStatusCode.Unauthorized, deleted.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RequireApiToken_InvalidOwnerCount_RejectsWithoutRecordingUsage(bool bothOwners)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRoutes<IdentityRoutes>());
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var account = await scope.ServiceProvider.GetRequiredService<ServiceAccounts>().CreateAsync("sync", ct);
        var issued = await tokens.CreateTokenAsync(new User { Id = 1 }, "phone", cancellationToken: ct);
        var rows = scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>().Set<PersonalAccessToken>();
        await rows.ExecuteUpdateAsync(update => update
            .SetProperty(token => token.UserId, bothOwners ? 1L : (long?)null)
            .SetProperty(token => token.ServiceAccountId, bothOwners ? account.Id : (long?)null), ct);

        using var response = await host.SendBearerAsync("/identity/token", issued.PlainTextToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null((await rows.SingleAsync(ct)).LastUsedAt);
    }

    [Fact]
    public async Task RequireApiToken_UnresolvableOwner_RejectsWithoutRecordingUsage()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRoutes<IdentityRoutes>());
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var owner = new User { Id = 1 };
        var issued = await tokens.CreateTokenAsync(owner, "desktop", cancellationToken: ct);
        var db = scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
        // Keep the token row when deleting its owner on this host's private SQLite connection.
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF", ct);
        Assert.Equal(1, await db.Set<User>().ExecuteDeleteAsync(ct));
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON", ct);

        using var response = await host.SendBearerAsync("/identity/token", issued.PlainTextToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(Assert.Single(await tokens.GetTokensAsync(owner, cancellationToken: ct)).LastUsedAt);
    }

    private sealed class MixedClaimsFactory(UserManager<User> users, IOptions<IdentityOptions> options)
        : UserClaimsPrincipalFactory<User>(users, options)
    {
        public override async Task<ClaimsPrincipal> CreateAsync(User user)
        {
            var principal = await base.CreateAsync(user);
            principal.AddIdentity(new ClaimsIdentity([new Claim("permission", "manage")], "Other"));

            return principal;
        }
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
        Assert.Equal(user.Id, (await auth.IdentityAsync())?.Id);
        Assert.True(auth.TokenCan("read"));
        Assert.True(auth.TokenCant("write"));
        context.User = new ClaimsPrincipal();
        Assert.Null(auth.CurrentAccessToken());
        Assert.Null(auth.Id());
        Assert.Null(await auth.IdentityAsync());
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ApiTokens<User>>().GetTokensAsync(user,
            cancellationToken: TestContext.Current.CancellationToken));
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
                group.Get("/service", async (Auth<User> auth) =>
                {
                    var account = auth.CurrentServiceAccount();
                    var serviceOnly = auth.Check() && auth.Id() is null && await auth.UserAsync() is null && await auth.IdentityAsync() == account;

                    return $"{account?.Id}:{account?.Name}:{serviceOnly}";
                }).RequireApiToken();
                group.Post("/issue", async (ServiceAccounts accounts, ApiTokens<User> tokens, CancellationToken ct) =>
                {
                    var account = await accounts.CreateAsync("sync", ct);

                    return (await tokens.CreateTokenAsync(account, "worker", cancellationToken: ct)).PlainTextToken;
                });
                group.Post("/revoke", async (ApiTokens<User> tokens, CancellationToken ct) =>
                    await tokens.RevokeCurrentTokenAsync(ct) ? Results.NoContent() : Results.BadRequest()).RequireApiToken();
                group.Post("/write", () => Results.NoContent());
                group.Post("/required", () => Results.NoContent()).WithMetadata(new RequireAntiforgeryTokenAttribute());
            }).RequireApiAuth();
        }

        private static string Identity(Auth<User> auth)
            => $"{auth.Id()}:{auth.CurrentAccessToken()?.Id}:{auth.TokenCan("read")}";
    }
}

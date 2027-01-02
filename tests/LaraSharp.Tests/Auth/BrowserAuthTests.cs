using System.Net;
using System.Security.Claims;
using LaraSharp.Auth;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class BrowserAuthTests
{
    [Theory]
    [InlineData(false, HttpStatusCode.OK)]
    [InlineData(true, HttpStatusCode.Redirect)]
    public async Task Guest_MultipleIdentities_FollowsApplicationSignIn(bool signedIn, HttpStatusCode expected)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithProvider<ExtraIdentityProvider>());

        if (signedIn)
        {
            using var login = await host.LoginAsync();
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            using var profile = await host.SendAsync("/private");
            Assert.Equal($"1:{BrowserAuthHost.Email}", await profile.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        using var guest = await host.SendAsync("/guest");
        Assert.Equal(expected, guest.StatusCode);
    }

    public sealed class ExtraIdentityProvider : LaraSharp.Foundation.ServiceProvider
    {
        public override void Boot(Application app)
        {
            app.NativeApp.UseWhen(context => context.Request.Path.Value is "/guest" or "/private", branch => branch.Use((context, next) =>
            {
                var extra = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")],
                    context.User.Identity?.IsAuthenticated == true ? null : "Other");
                context.User = new ClaimsPrincipal([extra, .. context.User.Identities]);

                return next(context);
            }));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithAuthentication_ReentrantConfiguration_RejectsOperationAndAllowsRetry(bool build)
    {
        var builder = Application.Configure([]).WithDatabase<BrowserAuthHost.Accounts>(_ =>
        {
        });

        Assert.Throws<InvalidOperationException>(() => builder.WithAuthentication<User>(options =>
        {
            if (build)
            {
                _ = builder.BuildAsync();
            }
            else
            {
                builder.WithAuthentication<User>();
            }
        }));

        builder.WithAuthentication<User>();
        Assert.Throws<InvalidOperationException>(() => builder.WithAuthentication<User>());
    }

    [Theory]
    [InlineData("/validate", HttpStatusCode.Unauthorized)]
    [InlineData("/trusted", HttpStatusCode.OK)]
    public async Task Authenticate_ValidationOrTrustedSignIn_OnlySignInPersists(string path, HttpStatusCode expected)
    {
        await using var host = await BrowserAuthHost.StartAsync();
        using var result = await host.SendAsync(path, HttpMethod.Post);
        Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
        using var after = await host.SendAsync("/api");
        Assert.Equal(expected, after.StatusCode);
    }

    [Theory]
    [InlineData("/login", "/private?tab=1", HttpStatusCode.Redirect)]
    [InlineData("/login", "/api", HttpStatusCode.Unauthorized)]
    [InlineData(null, "/private", HttpStatusCode.Unauthorized)]
    public async Task Challenge_Guest_UsesEndpointAndLoginConfiguration(string? login, string path, HttpStatusCode expected)
    {
        await using var host = await BrowserAuthHost.StartAsync(login);
        using var response = await host.SendAsync(path);
        Assert.Equal(expected, response.StatusCode);

        if (expected == HttpStatusCode.Redirect)
        {
            Assert.Equal("/login?ReturnUrl=/private?tab=1", Uri.UnescapeDataString(response.Headers.Location!.PathAndQuery));
        }
    }

    [Theory]
    [InlineData("/api", "GET", HttpStatusCode.Unauthorized)]
    [InlineData("/api/messages", "POST", HttpStatusCode.Unauthorized)]
    [InlineData("/api/settings/profile", "GET", HttpStatusCode.Unauthorized)]
    [InlineData("/api/anonymous", "GET", HttpStatusCode.OK)]
    [InlineData("/api/public", "GET", HttpStatusCode.OK)]
    public async Task RequireApiAuth_Guest_ProtectsGroupMembersUnlessAnonymous(string path, string method, HttpStatusCode expected)
    {
        await using var host = await BrowserAuthHost.StartAsync();
        using var response = await host.SendAsync(path, new HttpMethod(method), csrf: false);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Login_ValidCredentials_RestoresUserUntilLogout(bool remember)
    {
        await using var host = await BrowserAuthHost.StartAsync();
        using var login = await host.LoginAsync(remember, email: "ADA@example.com");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        BrowserAuthHost.AssertLoginCookie(login, remember);
        using var profile = await host.SendAsync("/private");
        Assert.Equal($"1:{BrowserAuthHost.Email}", await profile.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var guest = await host.SendAsync("/guest");
        Assert.Equal("/", guest.Headers.Location?.OriginalString);
        using var invalid = await host.SendAsync("/end", HttpMethod.Post, csrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var logout = await host.SendAsync("/end", HttpMethod.Post);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        using var after = await host.SendAsync("/api");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task Login_MissingToken_RejectsBeforeSignIn()
    {
        await using var host = await BrowserAuthHost.StartAsync();
        using var login = await host.LoginAsync(csrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        using var after = await host.SendAsync("/api");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Theory]
    [InlineData("/csrf/required", false, HttpStatusCode.BadRequest)]
    [InlineData("/csrf/required", true, HttpStatusCode.NoContent)]
    [InlineData("/csrf/disabled", false, HttpStatusCode.NoContent)]
    public async Task Antiforgery_ExplicitPolicy_HonorsEndpointMetadata(string path, bool includeToken, HttpStatusCode expected)
    {
        await using var host = await BrowserAuthHost.StartAsync();
        using var response = await host.SendAsync(path, HttpMethod.Post, csrf: includeToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Authenticate_DeletedOrRevokedUser_RejectsRememberCookieImmediately(bool delete, bool projectStamp)
    {
        await using var host = await BrowserAuthHost.StartAsync(projectStamp: projectStamp);
        using var login = await host.LoginAsync(remember: true);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = await users.FindByEmailAsync(BrowserAuthHost.Email);
        Assert.NotNull(user);
        Assert.True((delete ? await users.DeleteAsync(user) : await users.UpdateSecurityStampAsync(user)).Succeeded);
        using var profile = await host.SendAsync("/api");
        Assert.Equal(HttpStatusCode.Unauthorized, profile.StatusCode);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public async Task Authenticate_StampProjection_LoadsFullUserOnlyOnDemand(bool projectStamp, int fullUserCommands)
    {
        var commands = new List<string>();
        await using var host = await BrowserAuthHost.StartAsync(projectStamp: projectStamp, configureRoutes: builder =>
            builder.NativeBuilder.Services.ConfigureDbContext<BrowserAuthHost.Accounts>(options =>
                options.LogTo(commands.Add, [RelationalEventId.CommandExecuted])));
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();

        commands.Clear();
        using var session = await host.SendAsync("/api");
        session.EnsureSuccessStatusCode();
        var lookup = Assert.Single(commands);
        Assert.Contains("security_stamp", lookup);
        Assert.Equal(!projectStamp, lookup.Contains("password_hash", StringComparison.Ordinal));

        commands.Clear();
        using var profile = await host.SendAsync("/private");
        Assert.Equal($"1:{BrowserAuthHost.Email}", await profile.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(fullUserCommands, commands.Count);
    }

    [Fact]
    public async Task Authenticate_ExpiredSession_ReturnsUnauthorizedWithoutRedirect()
    {
        var clock = new TestClock();
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
            builder.NativeBuilder.Services.Configure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, options => options.TimeProvider = clock));
        using var login = await host.LoginAsync();
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var current = await host.SendAsync("/api");
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);

        clock.Advance(new BrowserAuthOptions().SessionLifetime + TimeSpan.FromSeconds(1));
        using var expired = await host.SendAsync("/api");
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [Fact]
    public async Task AttemptAsync_RepeatedFailures_ThrottlesNormalizedLogin()
    {
        await using var host = await BrowserAuthHost.StartAsync();
        await using var scope = host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = await users.FindByEmailAsync(BrowserAuthHost.Email);
        Assert.NotNull(user);
        Assert.True((await users.SetLockoutEnabledAsync(user, false)).Succeeded);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var denied = await host.LoginAsync(wrong: true);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        }

        using var limited = await host.LoginAsync(email: "ADA@example.com");
        Assert.Equal(HttpStatusCode.Unauthorized, limited.StatusCode);
    }
}

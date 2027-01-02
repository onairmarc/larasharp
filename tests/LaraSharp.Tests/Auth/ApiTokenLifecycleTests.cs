using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LaraSharp.Auth;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class ApiTokenLifecycleTests
{
    [Theory]
    [InlineData("")]
    [InlineData("42")]
    [InlineData("42|")]
    [InlineData("|secret")]
    [InlineData("0|secret")]
    [InlineData("042|secret")]
    [InlineData("+42|secret")]
    [InlineData("42\0|secret")]
    [InlineData("9223372036854775808|secret")]
    public void Parse_MalformedCredential_RejectsBeforeDatabaseLookup(string value)
        => Assert.Null(TokenCredential.Parse(value));

    [Fact]
    public async Task CreateTokenAsync_NamedAbilities_StoresOnlyTheSecretHashAndRoundTripsGrants()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
            builder.WithApiTokens(options => options.TokenPrefix = "test_"));
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var user = new User { Id = 1 };
        var issued = await tokens.CreateTokenAsync(user, "desktop", ["messages:read"], cancellationToken: ct);
        var saved = Assert.Single(await tokens.GetTokensAsync(user, cancellationToken: ct));
        Assert.StartsWith($"{saved.Id}|test_", issued.PlainTextToken);
        var secret = issued.PlainTextToken.Split('|')[1];
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret))), saved.TokenHash);
        Assert.DoesNotContain(secret, JsonSerializer.Serialize(issued));
        Assert.DoesNotContain(saved.TokenHash, JsonSerializer.Serialize(issued));
        Assert.DoesNotContain(secret, issued.ToString()!);
        Assert.Equal("desktop", saved.Name);
        Assert.True(saved.Can("messages:read"));
        Assert.False(saved.Can("Messages:read"));
        Assert.False(saved.Can("messages:write"));
        Assert.Null(saved.ExpiresAt);
        Assert.Equal(DateTimeKind.Utc, saved.CreatedAt.Kind);
        Assert.Equal(saved.CreatedAt, saved.UpdatedAt);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(2L)]
    public async Task CreateTokenAsync_InvalidUser_RejectsWithoutSavingToken(long ownerId)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens());
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var user = new User { Id = ownerId };

        await Assert.ThrowsAsync<ArgumentException>("user", () => tokens.CreateTokenAsync(user, "desktop", ["read"], cancellationToken: ct));
        Assert.False(await database.Set<PersonalAccessToken>().AnyAsync(ct));
    }

    [Fact]
    public async Task ApiTokens_UnconfiguredUserType_RejectsOwnerBeforeDatabaseAccess()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = new DbContext(new DbContextOptions<DbContext>());
        var tokens = new ApiTokens<User>(database, ApiTokenOptions.Create(null), TimeProvider.System, new HttpContextAccessor());
        IPrincipalIdentity owner = new OtherUser { Id = 1 };

        await Assert.ThrowsAsync<ArgumentException>("owner", () => tokens.CreateTokenAsync(owner, "desktop", cancellationToken: ct));
        await Assert.ThrowsAsync<ArgumentException>("owner", () => tokens.GetTokensAsync(owner, cancellationToken: ct));
        await Assert.ThrowsAsync<ArgumentException>("owner", () => tokens.RevokeTokenAsync(owner, 1, ct));
        await Assert.ThrowsAsync<ArgumentException>("owner", () => tokens.RevokeAllTokensAsync(owner, ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateTokenAsync_InvalidNameOrAbilities_RejectsBeforeOwnerLookup(bool serviceAccount)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = new DbContext(new DbContextOptions<DbContext>());
        var tokens = new ApiTokens<User>(database, ApiTokenOptions.Create(null), TimeProvider.System, new HttpContextAccessor());
        IPrincipalIdentity owner = serviceAccount ? new ServiceAccount { Id = 1, Name = "Reporter" } : new User { Id = 1 };
        var name = new string('a', PersonalAccessToken.MaxNameLength + 1);
        var ability = new string('a', 65_536);

        await Assert.ThrowsAsync<ArgumentException>("name", () => tokens.CreateTokenAsync(owner, " ", ["read"], cancellationToken: ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>("name", () => tokens.CreateTokenAsync(owner, name, cancellationToken: ct));
        await Assert.ThrowsAsync<ArgumentException>("abilities", () => tokens.CreateTokenAsync(owner, "desktop", [" "], cancellationToken: ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>("abilities", () => tokens.CreateTokenAsync(owner, "desktop", [ability], cancellationToken: ct));
    }

    [Fact]
    public async Task CreateTokenAsync_PendingChanges_LeavesChangesUnsavedAndIssuesNoToken()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens());
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var user = await database.Set<User>().SingleAsync(ct);
        user.Email = "pending@example.com";

        await Assert.ThrowsAsync<InvalidOperationException>(() => tokens.CreateTokenAsync(user, "desktop", cancellationToken: ct));

        Assert.Equal(EntityState.Modified, database.Entry(user).State);
        Assert.Equal(BrowserAuthHost.Email, await database.Set<User>().Select(owner => owner.Email).SingleAsync(ct));
        Assert.Empty(await tokens.GetTokensAsync(user, cancellationToken: ct));
        Assert.Empty(database.ChangeTracker.Entries<PersonalAccessToken>());
    }

    [Fact]
    public async Task VerifyCredentialAsync_OnlyValidCredentials_UpdateLastUse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens());
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var user = new User { Id = 1 };
        var issued = await tokens.CreateTokenAsync(user, "desktop", cancellationToken: ct);
        Assert.Null(await tokens.VerifyCredentialAsync("0" + issued.PlainTextToken, ct));
        Assert.Null(await tokens.VerifyCredentialAsync(issued.PlainTextToken + "x", ct));
        Assert.Null(await tokens.VerifyCredentialAsync(issued.AccessToken.TokenHash, ct));
        Assert.Null(Assert.Single(await tokens.GetTokensAsync(user, cancellationToken: ct)).LastUsedAt);

        var verified = (await tokens.VerifyCredentialAsync(issued.PlainTextToken, ct))?.Token;
        Assert.NotNull(verified);
        var authenticated = await tokens.RecordUsageAsync(verified, ct);
        Assert.NotNull(authenticated);
        Assert.True(authenticated.Can("messages:write"));
        var saved = Assert.Single(await tokens.GetTokensAsync(user, cancellationToken: ct));
        Assert.Equal(DateTimeKind.Utc, saved.LastUsedAt?.Kind);
        Assert.Equal(authenticated.LastUsedAt, saved.LastUsedAt);
        Assert.Equal(saved.UpdatedAt, saved.LastUsedAt);
    }

    [Fact]
    public async Task RecordUsageAsync_ServiceAccountDisabledAfterLookup_RejectsWithoutUpdatingUsage()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartWithApiTokensAsync(new TestClock());
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var accounts = scope.ServiceProvider.GetRequiredService<ServiceAccounts>();
        var account = await accounts.CreateAsync("sync", ct);
        var issued = await tokens.CreateTokenAsync(account, "worker", cancellationToken: ct);
        var verified = await tokens.VerifyCredentialAsync(issued.PlainTextToken, ct);
        Assert.Equal(account.Id, verified?.Account?.Id);
        var token = verified?.Token;
        Assert.NotNull(token);

        Assert.Equal(1, await accounts.SetEnabledAsync(account.Id, false, ct));
        Assert.Null(await tokens.RecordUsageAsync(token, ct));
        Assert.Null(Assert.Single(await tokens.GetTokensAsync(account, cancellationToken: ct)).LastUsedAt);
        Assert.Null(await tokens.VerifyCredentialAsync(issued.PlainTextToken, ct));

        Assert.Equal(1, await accounts.SetEnabledAsync(account.Id, true, ct));
        Assert.NotNull(await tokens.RecordUsageAsync(token, ct));
        Assert.Equal(1, await accounts.SetEnabledAsync(account.Id, false, ct));
        Assert.Null(await tokens.RecordUsageAsync(token, ct));
    }

    [Fact]
    public async Task RecordUsageAsync_UpdateInterval_ThrottlesWritesAndStillRejectsRevocation()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        var interval = TimeSpan.FromMinutes(1);
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
        {
            builder.NativeBuilder.Services.AddSingleton<TimeProvider>(clock);
            builder.WithApiTokens(options => options.UsageUpdateInterval = interval);
        });
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var owner = new User { Id = 1 };
        var issued = await tokens.CreateTokenAsync(owner, "sync", cancellationToken: ct);
        var first = (await tokens.VerifyCredentialAsync(issued.PlainTextToken, ct))?.Token;
        var concurrent = (await tokens.VerifyCredentialAsync(issued.PlainTextToken, ct))?.Token;
        Assert.NotNull(first);
        Assert.NotNull(concurrent);
        var start = clock.GetUtcNow().UtcDateTime;
        Assert.Equal(start, (await tokens.RecordUsageAsync(first, ct))?.LastUsedAt);
        clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(start, (await tokens.RecordUsageAsync(concurrent, ct))?.LastUsedAt);
        Assert.Equal(start, (await tokens.RecordUsageAsync(first, ct))?.LastUsedAt);
        Assert.Equal(start, Assert.Single(await tokens.GetTokensAsync(owner, cancellationToken: ct)).UpdatedAt);
        clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(start + interval, (await tokens.RecordUsageAsync(first, ct))?.LastUsedAt);
        Assert.True(await tokens.RevokeTokenAsync(owner, first.Id, ct));
        Assert.Null(await tokens.RecordUsageAsync(first, ct));
    }

    [Fact]
    public async Task RecordUsageAsync_EarlierRequest_PreservesLatestUseUntilRevoked()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        await using var host = await BrowserAuthHost.StartWithApiTokensAsync(clock);
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var user = new User { Id = 1 };
        var issued = await tokens.CreateTokenAsync(user, "desktop", cancellationToken: ct);
        clock.Advance(TimeSpan.FromMinutes(2));
        var latest = clock.GetUtcNow().UtcDateTime;
        var verified = (await tokens.VerifyCredentialAsync(issued.PlainTextToken, ct))?.Token;
        Assert.NotNull(verified);
        Assert.NotNull(await tokens.RecordUsageAsync(verified, ct));

        clock.Advance(TimeSpan.FromMinutes(-1));
        var earlier = await tokens.RecordUsageAsync(verified, ct);
        Assert.NotNull(earlier);
        Assert.Equal(latest, earlier.LastUsedAt);
        Assert.Equal(latest, earlier.UpdatedAt);
        var saved = Assert.Single(await tokens.GetTokensAsync(user, cancellationToken: ct));
        Assert.Equal(latest, saved.LastUsedAt);
        Assert.Equal(latest, saved.UpdatedAt);
        Assert.True(await tokens.RevokeTokenAsync(user, saved.Id, ct));
        Assert.Null(await tokens.RecordUsageAsync(verified, ct));
        Assert.Null(await tokens.VerifyCredentialAsync(issued.PlainTextToken, ct));
    }

    [Fact]
    public async Task RevokeTokenAsync_PagedTokens_RestrictsListingAndDeletionToOwner()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens());
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var owner = new User { Id = 1 };
        var other = new User { Id = 2 };
        var first = await tokens.CreateTokenAsync(owner, "first", [], cancellationToken: ct);
        var second = await tokens.CreateTokenAsync(owner, "second", cancellationToken: ct);
        Assert.False(first.AccessToken.Can("messages:read"));
        Assert.Equal(second.AccessToken.Id, Assert.Single(await tokens.GetTokensAsync(owner, 1, 1, ct)).Id);
        Assert.Equal(first.AccessToken.Id, Assert.Single(await tokens.GetTokensAsync(owner, 2, 1, ct)).Id);
        Assert.Empty(await tokens.GetTokensAsync(other, cancellationToken: ct));
        Assert.False(await tokens.RevokeCurrentTokenAsync(ct));
        Assert.False(await tokens.RevokeTokenAsync(other, first.AccessToken.Id, ct));
        Assert.Equal(0, await tokens.RevokeAllTokensAsync(other, ct));
        Assert.True(await tokens.RevokeTokenAsync(owner, first.AccessToken.Id, ct));
        Assert.Null(await tokens.VerifyCredentialAsync(first.PlainTextToken, ct));
        Assert.NotNull(await tokens.VerifyCredentialAsync(second.PlainTextToken, ct));
        Assert.Equal(1, await tokens.RevokeAllTokensAsync(owner, ct));
        Assert.Empty(await tokens.GetTokensAsync(owner, cancellationToken: ct));
    }

    [Fact]
    public async Task PruneExpiredAsync_NoGlobalLifetime_DeletesOnlyExplicitlyExpiredTokens()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        await using var host = await BrowserAuthHost.StartWithApiTokensAsync(clock);
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var user = new User { Id = 1 };
        var permanent = await tokens.CreateTokenAsync(user, "permanent", cancellationToken: ct);
        var hour = TimeSpan.FromHours(1);
        var expiring = await tokens.CreateTokenAsync(user, "temporary", expiresAt: clock.GetUtcNow() + hour, cancellationToken: ct);

        Assert.Equal(0, await tokens.PruneExpiredAsync(ct));
        clock.Advance(hour);
        Assert.Equal(1, await tokens.PruneExpiredAsync(ct));
        Assert.Null(await tokens.VerifyCredentialAsync(expiring.PlainTextToken, ct));
        Assert.NotNull(await tokens.VerifyCredentialAsync(permanent.PlainTextToken, ct));
        Assert.Equal(permanent.AccessToken.Id, Assert.Single(await tokens.GetTokensAsync(user, cancellationToken: ct)).Id);
    }

    [Fact]
    public async Task PruneExpiredAsync_GlobalAndExplicitDeadlines_RejectsAndDeletesAtEarlierDeadline()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        var hour = TimeSpan.FromHours(1);
        await using var host = await BrowserAuthHost.StartWithApiTokensAsync(clock, expiration: hour * 2);
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var user = new User { Id = 1 };
        var early = await tokens.CreateTokenAsync(user, "early", expiresAt: clock.GetUtcNow() + hour, cancellationToken: ct);
        var late = await tokens.CreateTokenAsync(user, "late", expiresAt: clock.GetUtcNow() + hour * 3, cancellationToken: ct);

        clock.Advance(hour);
        Assert.Null(await tokens.VerifyCredentialAsync(early.PlainTextToken, ct));
        Assert.NotNull(await tokens.VerifyCredentialAsync(late.PlainTextToken, ct));
        Assert.Equal(1, await tokens.PruneExpiredAsync(ct));
        Assert.Equal(late.AccessToken.Id, Assert.Single(await tokens.GetTokensAsync(user, cancellationToken: ct)).Id);

        clock.Advance(hour);
        Assert.Null(await tokens.VerifyCredentialAsync(late.PlainTextToken, ct));
        Assert.Equal(1, await tokens.PruneExpiredAsync(ct));
        Assert.Empty(await tokens.GetTokensAsync(user, cancellationToken: ct));
    }

    private sealed class OtherUser : Authenticatable;
}

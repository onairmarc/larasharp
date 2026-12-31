using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LaraSharp.Auth;
using LaraSharp.Tests.TestSupport;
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

    [Fact]
    public async Task AuthenticateAsync_OnlyValidCredentials_UpdateLastUse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens());
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var user = new User { Id = 1 };
        var issued = await tokens.CreateTokenAsync(user, "desktop", cancellationToken: ct);
        Assert.Null(await tokens.AuthenticateAsync("0" + issued.PlainTextToken, ct));
        Assert.Null(await tokens.AuthenticateAsync(issued.PlainTextToken + "x", ct));
        Assert.Null(await tokens.AuthenticateAsync(issued.AccessToken.TokenHash, ct));
        Assert.Null(Assert.Single(await tokens.GetTokensAsync(user, cancellationToken: ct)).LastUsedAt);

        var authenticated = await tokens.AuthenticateAsync(issued.PlainTextToken, ct);
        Assert.NotNull(authenticated);
        Assert.True(authenticated.Can("messages:write"));
        var saved = Assert.Single(await tokens.GetTokensAsync(user, cancellationToken: ct));
        Assert.Equal(DateTimeKind.Utc, saved.LastUsedAt?.Kind);
        Assert.Equal(authenticated.LastUsedAt, saved.LastUsedAt);
        Assert.Equal(saved.UpdatedAt, saved.LastUsedAt);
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
        Assert.Null(await tokens.AuthenticateAsync(first.PlainTextToken, ct));
        Assert.NotNull(await tokens.AuthenticateAsync(second.PlainTextToken, ct));
        Assert.Equal(1, await tokens.RevokeAllTokensAsync(owner, ct));
        Assert.Empty(await tokens.GetTokensAsync(owner, cancellationToken: ct));
    }

    [Fact]
    public async Task PruneExpiredAsync_GlobalAndExplicitDeadlines_RejectsAndDeletesAtEarlierDeadline()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        var hour = TimeSpan.FromHours(1);
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
        {
            builder.NativeBuilder.Services.AddSingleton<TimeProvider>(clock);
            builder.WithApiTokens(options => options.Expiration = hour * 2);
        });
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var user = new User { Id = 1 };
        var early = await tokens.CreateTokenAsync(user, "early", expiresAt: clock.GetUtcNow() + hour, cancellationToken: ct);
        var late = await tokens.CreateTokenAsync(user, "late", expiresAt: clock.GetUtcNow() + hour * 3, cancellationToken: ct);

        clock.Advance(hour);
        Assert.Null(await tokens.AuthenticateAsync(early.PlainTextToken, ct));
        Assert.NotNull(await tokens.AuthenticateAsync(late.PlainTextToken, ct));
        Assert.Equal(1, await tokens.PruneExpiredAsync(ct));
        Assert.Equal(late.AccessToken.Id, Assert.Single(await tokens.GetTokensAsync(user, cancellationToken: ct)).Id);

        clock.Advance(hour);
        Assert.Null(await tokens.AuthenticateAsync(late.PlainTextToken, ct));
        Assert.Equal(1, await tokens.PruneExpiredAsync(ct));
        Assert.Empty(await tokens.GetTokensAsync(user, cancellationToken: ct));
    }
}

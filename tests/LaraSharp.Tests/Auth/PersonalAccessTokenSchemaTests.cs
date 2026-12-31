using System.Text;
using LaraSharp.Auth;
using LaraSharp.Auth.Database.Migrations;
using LaraSharp.Database.Migrations;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class PersonalAccessTokenSchemaTests
{
    [Theory]
    [InlineData("", 65_531)]
    [InlineData("\\", 65_529)]
    [InlineData("é", 65_525)]
    [InlineData("", 65_524, "read")]
    public void ValidateAbilities_JsonEscapingAndArrayOverhead_CountsStoredBytes(string prefix, int padding, params string[] otherAbilities)
    {
        var ability = prefix + new string('a', padding);
        var token = new PersonalAccessToken { Abilities = PersonalAccessToken.ValidateAbilities([ability, .. otherAbilities]) };

        Assert.Equal(65_535, Encoding.UTF8.GetByteCount(token.AbilitiesJson));
        Assert.Throws<ArgumentOutOfRangeException>("abilities", () => PersonalAccessToken.ValidateAbilities([ability + "a", .. otherAbilities]));
    }

    [Fact]
    public async Task WithApiTokens_SharedContextType_IsolatesModelsAndTargetsSelectedUser()
    {
        await using var browser = await Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseSqlite("Data Source=:memory:"))
            .WithAuthentication<Member>()
            .BuildAsync();
        await using var api = await Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseSqlite("Data Source=:memory:"))
            .WithAuthentication<Member>()
            .WithApiTokens(options => options.RegisterMigrations = false)
            .BuildAsync();
        await using var browserScope = browser.NativeApp.Services.CreateAsyncScope();
        await using var apiScope = api.NativeApp.Services.CreateAsyncScope();
        var withoutTokens = browserScope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
        var withTokens = apiScope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();

        Assert.Null(withoutTokens.Model.FindEntityType(typeof(PersonalAccessToken)));
        Assert.Null(withoutTokens.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(PersonalAccessToken)));
        Assert.Equal(CreateUsers.Registration.Name, Assert.Single(apiScope.ServiceProvider.GetRequiredService<MigrationRegistry>()).Name);

        foreach (var model in new[] { withTokens.Model, withTokens.GetService<IDesignTimeModel>().Model })
        {
            var entity = model.FindEntityType(typeof(PersonalAccessToken));
            Assert.NotNull(entity);
            var owner = Assert.Single(entity.GetForeignKeys());
            Assert.Equal(typeof(Member), owner.PrincipalEntityType.ClrType);
            Assert.Equal(nameof(PersonalAccessToken.UserId), Assert.Single(owner.Properties).Name);
            Assert.Equal(DeleteBehavior.Cascade, owner.DeleteBehavior);
        }

        var cancellation = TestContext.Current.CancellationToken;
        await withTokens.Database.OpenConnectionAsync(cancellation);
        await withTokens.Database.EnsureCreatedAsync(cancellation);
        var ownerAccount = new Member { Email = "member@example.com" };
        Assert.True((await apiScope.ServiceProvider.GetRequiredService<UserManager<Member>>().CreateAsync(ownerAccount)).Succeeded);
        var tokens = apiScope.ServiceProvider.GetRequiredService<ApiTokens<Member>>();
        var issued = await tokens.CreateTokenAsync(ownerAccount, "phone", cancellationToken: cancellation);
        Assert.Equal(ownerAccount.Id, (await tokens.VerifyCredentialAsync(issued.PlainTextToken, cancellation))?.UserId);
    }

    private sealed class Member : Authenticatable;
}

public sealed class PersonalAccessTokenMySqlSchemaTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
{
    [Fact]
    public Task CreatePersonalAccessTokens_ExistingUsers_AddsIndexedTokensAndRollsBackIndependently()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var cancellation = TestContext.Current.CancellationToken;
            await using var app = await Application.Configure([])
                .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithAuthentication()
                .WithApiTokens()
                .BuildAsync();
            await using var scope = app.NativeApp.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
            var initial = new MigrationRunner(db, new MigrationRegistry([CreateUsers.Registration]));
            Assert.Equal(1, await initial.MigrateAsync(cancellation));
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var owner = new User { Email = "ada@example.com" };
            Assert.True((await users.CreateAsync(owner)).Succeeded);

            var runner = scope.ServiceProvider.GetRequiredService<MigrationRunner>();
            Assert.Equal(1, await runner.MigrateAsync(cancellation));
            Assert.Equal(0, await runner.MigrateAsync(cancellation));
            var indexes = await db.Database.SqlQueryRaw<string>(
                """
                SELECT CONCAT(column_name, ':', non_unique) AS Value FROM information_schema.statistics
                WHERE table_schema = DATABASE() AND table_name = 'personal_access_tokens'
                """).ToListAsync(cancellation);
            Assert.Contains("user_id:1", indexes);
            Assert.Contains("expires_at:1", indexes);
            Assert.Contains("token:0", indexes);

            var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
            var expiry = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(7));
            var issued = await tokens.CreateTokenAsync(owner, "phone", ["read"], expiry, cancellation);
            var saved = await db.Set<PersonalAccessToken>().AsNoTracking().SingleAsync(cancellation);
            Assert.True(saved.Id > 0);
            Assert.Equal(issued.AccessToken.Id, saved.Id);
            Assert.Equal(owner.Id, saved.UserId);
            Assert.Equal("phone", saved.Name);
            Assert.Equal("read", Assert.Single(saved.Abilities));
            Assert.Equal(64, saved.TokenHash.Length);
            Assert.Null(saved.LastUsedAt);
            Assert.Equal(expiry.UtcDateTime, saved.ExpiresAt);
            Assert.Equal(DateTimeKind.Utc, saved.ExpiresAt?.Kind);
            Assert.Equal(DateTimeKind.Utc, saved.CreatedAt.Kind);
            Assert.Equal(DateTimeKind.Utc, saved.UpdatedAt.Kind);
            var verified = await tokens.VerifyCredentialAsync(issued.PlainTextToken, cancellation);
            Assert.NotNull(verified);
            Assert.NotNull(await tokens.RecordUsageAsync(verified, cancellation));
            var used = Assert.Single(await tokens.GetTokensAsync(owner, cancellationToken: cancellation));
            Assert.Equal(DateTimeKind.Utc, used.LastUsedAt?.Kind);

            Assert.Equal(1, await runner.RollbackAsync(cancellation));
            Assert.Equal(0, await db.Database.SqlQueryRaw<int>(
                    "SELECT COUNT(*) AS Value FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'personal_access_tokens'")
                .SingleAsync(cancellation));
            Assert.True(await db.Set<User>().AnyAsync(user => user.Id == owner.Id, cancellation));
        });

    [Fact]
    public Task CreatePersonalAccessTokens_DeletedOwner_RemovesTokensInDatabase()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var cancellation = TestContext.Current.CancellationToken;
            await using var app = await Application.Configure([])
                .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithAuthentication()
                .WithApiTokens()
                .MigrateOnStartup()
                .BuildAsync();
            await using var scope = app.NativeApp.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
            var owner = new User { Email = "grace@example.com" };
            Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<User>>().CreateAsync(owner)).Succeeded);
            var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
            await tokens.CreateTokenAsync(owner, "phone", cancellationToken: cancellation);
            Assert.True(await db.Set<PersonalAccessToken>().AnyAsync(cancellation));

            Assert.Equal(1, await db.Set<User>().Where(user => user.Id == owner.Id).ExecuteDeleteAsync(cancellation));
            Assert.False(await db.Set<PersonalAccessToken>().AnyAsync(cancellation));
        });
}
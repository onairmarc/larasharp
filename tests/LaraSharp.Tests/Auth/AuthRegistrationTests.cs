using LaraSharp.Auth;
using LaraSharp.Auth.Database.Migrations;
using LaraSharp.Database.Migrations;
using LaraSharp.Database.Models;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class AuthRegistrationTests
{
    [Fact]
    public async Task WithAuthentication_UserAlreadyInRegistry_PreservesBothModelsAtRuntimeAndDesignTime()
    {
        await using var app = await Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseSqlite("Data Source=:memory:"),
                models => models.AddRegistry<MemberRegistry>())
            .WithAuthentication<Member>()
            .BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();

        foreach (var model in new[] { db.Model, db.GetService<IDesignTimeModel>().Model })
        {
            Assert.Equivalent(new[] { typeof(Member), typeof(Team) }, model.GetEntityTypes().Select(entity => entity.ClrType), strict: true);
        }
    }

    [Fact]
    public async Task WithAuthentication_SharedContextType_IsolatesDefaultCustomAndUnauthenticatedModels()
    {
        await using var guest = await Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseSqlite("Data Source=:memory:"))
            .BuildAsync();
        await using var standard = await Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseSqlite("Data Source=:memory:"))
            .WithAuthentication()
            .BuildAsync();
        await using var custom = await Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseSqlite("Data Source=:memory:"))
            .WithAuthentication<Member>()
            .BuildAsync();

        await using var guestScope = guest.NativeApp.Services.CreateAsyncScope();
        await using var standardScope = standard.NativeApp.Services.CreateAsyncScope();
        await using var customScope = custom.NativeApp.Services.CreateAsyncScope();
        Assert.Empty(guestScope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>().Model.GetEntityTypes());
        var standardModel = standardScope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>().Model;
        Assert.Equal(typeof(User), Assert.Single(standardModel.GetEntityTypes()).ClrType);
        var db = customScope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
        Assert.Equal(typeof(Member), Assert.Single(db.Model.GetEntityTypes()).ClrType);
        Assert.Equal("202612280001_create_users", Assert.Single(customScope.ServiceProvider.GetRequiredService<MigrationRegistry>()).Name);

        var token = TestContext.Current.CancellationToken;
        await db.Database.OpenConnectionAsync(token);
        Assert.True(await db.Database.EnsureCreatedAsync(token));
        var users = customScope.ServiceProvider.GetRequiredService<UserManager<Member>>();
        Assert.True((await users.CreateAsync(new Member { Email = "ada@example.com", DisplayName = "Ada" })).Succeeded);
        db.ChangeTracker.Clear();
        Assert.Equal("Ada", (await users.FindByEmailAsync("ada@example.com"))?.DisplayName);
    }

    [Fact]
    public async Task WithAuthentication_DuplicateMigration_AllowsRetryWithApplicationOwnedSchema()
    {
        var existing = new MigrationRegistration("202612280001_create_users", () => new CreateUsers());
        var builder = Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseSqlite("Data Source=:memory:"))
            .WithMigrations(existing);

        Assert.Throws<ArgumentException>(() => builder.WithAuthentication());
        await using var app = await builder.WithAuthentication(options => options.RegisterMigrations = false).BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        Assert.Same(existing, Assert.Single(scope.ServiceProvider.GetRequiredService<MigrationRegistry>()));
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>().Model.FindEntityType(typeof(User)));
        Assert.Single(scope.ServiceProvider.GetServices<Auth<User>>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AuthFeature_DuplicateMigration_RetryDoesNotKeepServiceAccountMigration(bool useTokens)
    {
        var existing = useTokens ? SupportServiceAccountTokens.Registration : CreateRBACTables.Registration;
        var builder = Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseSqlite("Data Source=:memory:"))
            .WithAuthentication(options => options.RegisterMigrations = false)
            .WithMigrations(existing);

        if (useTokens)
        {
            Assert.Throws<ArgumentException>(() => builder.WithApiTokens());
            builder.WithApiTokens(options => options.RegisterMigrations = false);
        }
        else
        {
            Assert.Throws<ArgumentException>(() => builder.WithRBAC());
            builder.WithRBAC(options => options.RegisterMigrations = false);
        }

        await using var app = await builder.BuildAsync();
        Assert.Same(existing, Assert.Single(app.NativeApp.Services.GetRequiredService<MigrationRegistry>()));
    }

    private sealed class MemberRegistry : IGeneratedModelRegistry
    {
        public static IReadOnlyList<Type> Models
            => [typeof(Member), typeof(Team)];
    }

    private sealed class Team : Model
    {
        public long Id { get; set; }
    }

    private sealed class Member : Authenticatable
    {
        public string DisplayName { get; set; } = "";
    }
}

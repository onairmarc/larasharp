using LaraSharp.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class UserStoreTests : IAsyncLifetime
{
    private const string Password = "Test-password-42!";
    private readonly User _user = new() { Email = "Ada@example.com" };
    private readonly ServiceProvider _services;
    private readonly StoreContext _db;
    private readonly UserManager<User> _manager;

    public UserStoreTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<StoreContext>(options => options.UseSqlite("Data Source=:memory:"));
        services.AddScoped<IUserStore<User>>(provider => new UserStore<User>(provider.GetRequiredService<StoreContext>()));
        services.AddIdentityCore<User>(options => options.User.RequireUniqueEmail = true);
        _services = services.BuildServiceProvider();
        _db = _services.GetRequiredService<StoreContext>();
        _manager = _services.GetRequiredService<UserManager<User>>();
    }

    public async ValueTask InitializeAsync()
    {
        var token = TestContext.Current.CancellationToken;
        await _db.Database.OpenConnectionAsync(token);
        await _db.Database.EnsureCreatedAsync(token);
    }

    public ValueTask DisposeAsync()
        => _services.DisposeAsync();

    [Fact]
    public async Task FindByIdAsync_RepeatedLookups_ReuseOnlyTheMatchingTrackedUser()
    {
        Assert.True((await _manager.CreateAsync(_user)).Succeeded);
        var id = await _manager.GetUserIdAsync(_user);
        _db.ChangeTracker.Clear();

        var saved = await _manager.FindByIdAsync(id);
        Assert.NotNull(saved);
        Assert.Same(saved, await _manager.FindByIdAsync(id));
        Assert.Null(await _manager.FindByIdAsync("0"));
        Assert.Same(saved, await _manager.FindByIdAsync(id));

        _db.ChangeTracker.Clear();
        var reloaded = await _manager.FindByIdAsync(id);
        Assert.NotNull(reloaded);
        Assert.NotSame(saved, reloaded);
        Assert.Equal(saved.Id, reloaded.Id);
    }

    [Fact]
    public async Task CreateAsync_MixedCaseEmail_PersistsEmailAsUserName()
    {
        Assert.True((await _manager.CreateAsync(_user, Password)).Succeeded);
        _db.ChangeTracker.Clear();

        var saved = await _manager.FindByEmailAsync("ada@EXAMPLE.COM");
        Assert.NotNull(saved);
        Assert.True(saved.Id > 0);
        Assert.Equal("Ada@example.com", await _manager.GetUserNameAsync(saved));
        Assert.Equal("ADA@EXAMPLE.COM", saved.NormalizedEmail);
        Assert.Equal(saved.Id, (await _manager.FindByNameAsync("ada@example.com"))?.Id);
        Assert.False(string.IsNullOrEmpty(await _manager.GetSecurityStampAsync(saved)));
        Assert.True(await _manager.CheckPasswordAsync(saved, Password));
        Assert.False(await _manager.CheckPasswordAsync(saved, "wrong"));
    }

    [Fact]
    public async Task CreateAsync_DuplicateEmailWithDifferentCase_RejectsSecondUser()
    {
        Assert.True((await _manager.CreateAsync(_user)).Succeeded);
        _db.ChangeTracker.Clear();

        var result = await _manager.CreateAsync(new User { Email = "ada@EXAMPLE.com" });

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Code == nameof(IdentityErrorDescriber.DuplicateEmail));
        var saved = await _db.Users.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(_user.Id, saved.Id);
    }

    [Fact]
    public async Task CreateAsync_DuplicateAfterValidation_ReturnsDuplicateEmailAndAllowsNextSave()
    {
        Assert.True((await _manager.CreateAsync(_user)).Succeeded);
        var store = _services.GetRequiredService<IUserStore<User>>();
        var duplicate = new User { Email = "ada@example.com", NormalizedEmail = _user.NormalizedEmail };

        var result = await store.CreateAsync(duplicate, TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(IdentityErrorDescriber.DuplicateEmail), Assert.Single(result.Errors).Code);
        Assert.True((await _manager.CreateAsync(new User { Email = "grace@example.com" })).Succeeded);
    }

    [Fact]
    public async Task UpdateAsync_DuplicateAfterValidation_AllowsCorrectedRetryOnSameUser()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.True((await _manager.CreateAsync(_user)).Succeeded);
        var other = new User { Email = "grace@example.com" };
        Assert.True((await _manager.CreateAsync(other)).Succeeded);
        var store = _services.GetRequiredService<IUserStore<User>>();
        _user.Email = other.Email;
        _user.NormalizedEmail = other.NormalizedEmail;

        var result = await store.UpdateAsync(_user, token);

        Assert.Equal(nameof(IdentityErrorDescriber.DuplicateEmail), Assert.Single(result.Errors).Code);
        _user.Email = "corrected@example.com";
        _user.NormalizedEmail = _manager.NormalizeEmail(_user.Email)!;
        Assert.True((await store.UpdateAsync(_user, token)).Succeeded);
        _db.ChangeTracker.Clear();
        Assert.Equal(_user.Id, (await _manager.FindByEmailAsync(_user.Email))?.Id);
    }

    [Fact]
    public async Task SetEmailAsync_VerifiedUser_ClearsVerificationAndRotatesSecurityStamp()
    {
        var store = Assert.IsAssignableFrom<IUserEmailStore<User>>(_services.GetRequiredService<IUserStore<User>>());
        await store.SetEmailConfirmedAsync(_user, true, TestContext.Current.CancellationToken);
        Assert.True((await _manager.CreateAsync(_user)).Succeeded);
        _db.ChangeTracker.Clear();
        var verified = await _manager.FindByEmailAsync(_user.Email);
        Assert.NotNull(verified);
        Assert.True(await _manager.IsEmailConfirmedAsync(verified));
        Assert.Equal(DateTimeKind.Utc, verified.EmailVerifiedAt?.Kind);
        var stamp = await _manager.GetSecurityStampAsync(verified);

        Assert.True((await _manager.SetEmailAsync(verified, "new@example.com")).Succeeded);
        _db.ChangeTracker.Clear();

        Assert.Null(await _manager.FindByEmailAsync(_user.Email));
        var updated = await _manager.FindByEmailAsync("new@example.com");
        Assert.NotNull(updated);
        Assert.Null(updated.EmailVerifiedAt);
        Assert.NotEqual(stamp, await _manager.GetSecurityStampAsync(updated));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateOrDeleteAsync_StaleUser_ReturnsConcurrencyFailure(bool delete)
    {
        Assert.True((await _manager.CreateAsync(_user)).Succeeded);
        var id = await _manager.GetUserIdAsync(_user);
        _db.ChangeTracker.Clear();
        var current = await _manager.FindByIdAsync(id);
        Assert.NotNull(current);
        Assert.True((await _manager.SetEmailAsync(current, "new@example.com")).Succeeded);
        _db.ChangeTracker.Clear();

        var result = delete ? await _manager.DeleteAsync(_user) : await _manager.UpdateAsync(_user);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure));
        Assert.Equal("new@example.com", (await _manager.FindByIdAsync(id))?.Email);
        Assert.Equal(_user.Id, (await _manager.FindByNameAsync("NEW@example.com"))?.Id);
    }

    [Fact]
    public async Task CheckPasswordAsync_OlderHash_PersistsUpgradedHash()
    {
        var legacy = new PasswordHasher<User>(Options.Create(new PasswordHasherOptions { IterationCount = 1000 }));
        var original = legacy.HashPassword(_user, Password);
        _user.PasswordHash = original;
        Assert.True((await _manager.CreateAsync(_user)).Succeeded);

        Assert.True(await _manager.CheckPasswordAsync(_user, Password));

        var saved = await _db.Users.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        Assert.NotEqual(original, saved.PasswordHash);
        Assert.NotNull(saved.PasswordHash);
        Assert.Equal(PasswordVerificationResult.Success, _manager.PasswordHasher.VerifyHashedPassword(saved, saved.PasswordHash, Password));
    }

    [Fact]
    public async Task AccessFailedAsync_ThresholdReached_PersistsLockoutAndResetsFailureCount()
    {
        _manager.Options.Lockout.MaxFailedAccessAttempts = 2;
        Assert.True((await _manager.CreateAsync(_user)).Succeeded);
        Assert.True((await _manager.AccessFailedAsync(_user)).Succeeded);
        _db.ChangeTracker.Clear();
        var saved = await _manager.FindByEmailAsync(_user.Email);
        Assert.NotNull(saved);
        Assert.Equal(1, await _manager.GetAccessFailedCountAsync(saved));
        Assert.False(await _manager.IsLockedOutAsync(saved));

        Assert.True((await _manager.AccessFailedAsync(saved)).Succeeded);
        _db.ChangeTracker.Clear();

        var locked = await _manager.FindByEmailAsync(_user.Email);
        Assert.NotNull(locked);
        Assert.True(await _manager.IsLockedOutAsync(locked));
        Assert.Equal(0, await _manager.GetAccessFailedCountAsync(locked));
    }

    [Fact]
    public async Task DeleteAsync_ExistingUser_RemovesUserFromDatabase()
    {
        Assert.True((await _manager.CreateAsync(_user)).Succeeded);
        var id = await _manager.GetUserIdAsync(_user);

        Assert.True((await _manager.DeleteAsync(_user)).Succeeded);
        _db.ChangeTracker.Clear();

        Assert.Null(await _manager.FindByIdAsync(id));
        Assert.Null(await _manager.FindByEmailAsync(_user.Email));
    }

    private sealed class User : Authenticatable;

    private sealed class StoreContext(DbContextOptions<StoreContext> options) : DbContext(options)
    {
        public DbSet<User> Users
            => Set<User>();
    }
}

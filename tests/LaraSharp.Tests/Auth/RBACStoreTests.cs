using LaraSharp.Auth;
using LaraSharp.Auth.RBAC;
using LaraSharp.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class RBACStoreTests
{
    [Fact]
    public async Task SyncRoles_FailedSave_DiscardsFailedChangesAndPreservesTrackedUser()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithRBAC());
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
        var store = scope.ServiceProvider.GetRequiredService<IRBACStore>();
        var user = await db.Set<User>().AsTracking().SingleAsync(cancellation);
        var principal = new PrincipalId(user.Id);
        await store.ChangeRolesAsync(principal, null, ["reader"], RBACChange.Add);
        await db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER reject_role BEFORE INSERT ON role_user BEGIN SELECT RAISE(ABORT, 'rejected'); END", cancellation);

        await Assert.ThrowsAsync<DbUpdateException>(() => store.ChangeRolesAsync(principal, null, ["editor"], RBACChange.Sync));

        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal(EntityState.Unchanged, db.Entry(user).State);
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_role", cancellation);
        user.EmailVerifiedAt = DateTime.UtcNow;
        Assert.Equal(1, await db.SaveChangesAsync(cancellation));
        Assert.Equal("reader", Assert.Single((await store.GetAsync(principal, null)).Roles));
        await store.ChangeRolesAsync(principal, null, ["writer"], RBACChange.Add);
        Assert.Equal(["reader", "writer"], (await store.GetAsync(principal, null)).Roles.Order(StringComparer.Ordinal));
        Assert.False(await db.Set<Role>().AnyAsync(role => role.Name == "editor", cancellation));
    }

    [Theory]
    [InlineData(RBACChange.Add)]
    [InlineData(RBACChange.Sync)]
    public async Task ChangeGrants_CallerRollsBack_CanRetryOnSameContext(RBACChange change)
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithRBAC());
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
        var store = scope.ServiceProvider.GetRequiredService<IRBACStore>();
        var principal = new PrincipalId(1);
        await store.ChangeRolePermissionsAsync("reader", ["read"], RBACChange.Add);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellation))
        {
            await store.ChangeRolesAsync(principal, null, ["reader"], change);
            await store.ChangeRolePermissionsAsync("reader", ["export"], change);
            await transaction.RollbackAsync(cancellation);
        }

        Assert.Empty((await store.GetAsync(principal, null)).Roles);
        await store.ChangeRolesAsync(principal, null, ["reader"], change);
        await store.ChangeRolePermissionsAsync("reader", ["export"], change);
        Assert.Contains("export", (await store.GetAsync(principal, null)).Permissions);
    }
}

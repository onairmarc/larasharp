using LaraSharp.Auth;
using LaraSharp.Auth.RBAC;
using LaraSharp.Database.Migrations;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class RBACConcurrencyTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
{
    public enum Target
    {
        UserRoles,
        ServiceAccountRoles,
        NewRole,
        ExistingRole
    }

    [Theory]
    [InlineData(Target.UserRoles, false)]
    [InlineData(Target.ServiceAccountRoles, false)]
    [InlineData(Target.NewRole, false)]
    [InlineData(Target.ExistingRole, false)]
    [InlineData(Target.UserRoles, true)]
    [InlineData(Target.ServiceAccountRoles, true)]
    [InlineData(Target.NewRole, true)]
    [InlineData(Target.ExistingRole, true)]
    public Task Sync_OverlappingReplacements_LeavesOnlyTheLastSet(Target target, bool priorSnapshot)
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var cancellation = TestContext.Current.CancellationToken;
            await using var app = await Application.Configure([])
                .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithAuthentication<Member>()
                .WithRBAC()
                .BuildAsync();
            await using var first = app.NativeApp.Services.CreateAsyncScope();
            await using var second = app.NativeApp.Services.CreateAsyncScope();
            var services = first.ServiceProvider;
            await services.GetRequiredService<MigrationRunner>().MigrateAsync(cancellation);
            var firstStore = services.GetRequiredService<IRBACStore>();
            var secondStore = second.ServiceProvider.GetRequiredService<IRBACStore>();
            var db = services.GetRequiredService<BrowserAuthHost.Accounts>();
            var secondDb = second.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
            PrincipalId principal;

            if (target == Target.ServiceAccountRoles)
            {
                var account = await services.GetRequiredService<ServiceAccounts>().CreateAsync("Importer", cancellation);
                principal = new PrincipalId(account.Id, IsServiceAccount: true);
            }
            else
            {
                var user = new Member { Email = "member@example.com" };
                Assert.True((await services.GetRequiredService<UserManager<Member>>().CreateAsync(user)).Succeeded);
                principal = new PrincipalId(user.Id);
            }

            if (target == Target.ExistingRole)
            {
                await firstStore.ChangeRolesAsync(principal, 42, ["reader"], RBACChange.Add);
            }

            Task SyncAsync(IRBACStore store, params string[] names)
                => target switch
                {
                    Target.UserRoles or Target.ServiceAccountRoles => store.ChangeRolesAsync(principal, 42, names, RBACChange.Sync),
                    Target.NewRole or Target.ExistingRole => store.ChangeRolePermissionsAsync("reader", names, RBACChange.Sync),
                    _ => throw new ArgumentOutOfRangeException(nameof(target))
                };

            await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
            await SyncAsync(firstStore, "first", "shared");
            Assert.Same(transaction, db.Database.CurrentTransaction);
            await secondDb.Database.OpenConnectionAsync(cancellation);
            await using var otherTransaction = priorSnapshot ? await secondDb.Database.BeginTransactionAsync(cancellation) : null;

            if (priorSnapshot)
            {
                await secondStore.GetAsync(principal, 42);
            }

            var waiter = ((MySqlConnection)secondDb.Database.GetDbConnection()).ServerThread;
            await CommitWhenBlockedAsync(db, waiter, SyncAsync(secondStore, "second", "shared"), cancellation);

            if (otherTransaction is not null)
            {
                await otherTransaction.CommitAsync(cancellation);
            }

            if (target == Target.NewRole)
            {
                await firstStore.ChangeRolesAsync(principal, 42, ["reader"], RBACChange.Add);
            }

            var grants = await firstStore.GetAsync(principal, 42);
            var actual = target is Target.UserRoles or Target.ServiceAccountRoles ? grants.Roles : grants.Permissions;
            Assert.Equal(["second", "shared"], actual.Order(StringComparer.Ordinal));
        });

    [Theory]
    [InlineData(RBACChange.Add)]
    [InlineData(RBACChange.Sync)]
    public Task ChangeGrants_DifferentOwnersCreateSameNames_BothReceiveGrants(RBACChange change)
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var cancellation = TestContext.Current.CancellationToken;
            await using var app = await Application.Configure([])
                .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithAuthentication<Member>()
                .WithRBAC()
                .BuildAsync();
            await using var first = app.NativeApp.Services.CreateAsyncScope();
            await using var second = app.NativeApp.Services.CreateAsyncScope();
            var services = first.ServiceProvider;
            await services.GetRequiredService<MigrationRunner>().MigrateAsync(cancellation);
            var accounts = services.GetRequiredService<ServiceAccounts>();
            var left = new PrincipalId((await accounts.CreateAsync("Left", cancellation)).Id, IsServiceAccount: true);
            var right = new PrincipalId((await accounts.CreateAsync("Right", cancellation)).Id, IsServiceAccount: true);
            var firstStore = services.GetRequiredService<IRBACStore>();
            var secondStore = second.ServiceProvider.GetRequiredService<IRBACStore>();
            var firstDb = services.GetRequiredService<BrowserAuthHost.Accounts>();
            var secondDb = second.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
            await secondDb.Database.OpenConnectionAsync(cancellation);
            var waiter = ((MySqlConnection)secondDb.Database.GetDbConnection()).ServerThread;

            await using (var roles = await firstDb.Database.BeginTransactionAsync(cancellation))
            await using (var otherRoles = await secondDb.Database.BeginTransactionAsync(cancellation))
            {
                await secondStore.GetAsync(right, null);
                await firstStore.ChangeRolesAsync(left, null, ["reader", "left"], change);
                var pending = secondStore.ChangeRolesAsync(right, null, ["right", "reader"], change);
                await CommitWhenBlockedAsync(firstDb, waiter, pending, cancellation);
                await otherRoles.CommitAsync(cancellation);
            }

            await using (var permissions = await firstDb.Database.BeginTransactionAsync(cancellation))
            await using (var otherPermissions = await secondDb.Database.BeginTransactionAsync(cancellation))
            {
                await secondStore.GetAsync(right, null);
                await firstStore.ChangeRolePermissionsAsync("left", ["read"], change);
                var pending = secondStore.ChangeRolePermissionsAsync("right", ["read"], change);
                await CommitWhenBlockedAsync(firstDb, waiter, pending, cancellation);
                await otherPermissions.CommitAsync(cancellation);
            }

            foreach (var principal in new[] { left, right })
            {
                var grants = await firstStore.GetAsync(principal, null);
                Assert.Contains("reader", grants.Roles);
                Assert.Equal("read", Assert.Single(grants.Permissions));
            }
        });

    private static async Task CommitWhenBlockedAsync(DbContext first, int waiter, Task pending, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        try
        {
            var waits = first.Database.SqlQuery<int>($"""
                                                      SELECT 1 AS Value
                                                      FROM performance_schema.data_lock_waits w
                                                      JOIN performance_schema.threads requester ON requester.THREAD_ID = w.REQUESTING_THREAD_ID
                                                      JOIN performance_schema.threads blocker ON blocker.THREAD_ID = w.BLOCKING_THREAD_ID
                                                      WHERE requester.PROCESSLIST_ID = {waiter} AND blocker.PROCESSLIST_ID = CONNECTION_ID()
                                                      """);

            while (!await waits.AnyAsync(timeout.Token))
            {
                if (pending.IsCompleted)
                {
                    Assert.Fail("The second write completed without waiting for the first transaction.");
                }

                await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
            }
        }
        catch (Exception error)
        {
            await first.Database.RollbackTransactionAsync(CancellationToken.None);
            await pending;

            if (timeout.IsCancellationRequested && !cancellation.IsCancellationRequested)
            {
                throw new TimeoutException($"MySQL did not report connection {waiter} waiting for the first transaction within 10 seconds.", error);
            }

            throw;
        }

        await first.Database.CommitTransactionAsync(cancellation);
        await pending;
    }

    private sealed class Member : Authenticatable;
}
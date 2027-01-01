using LaraSharp.Auth;
using LaraSharp.Auth.RBAC;
using LaraSharp.Database.Migrations;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class RBACConcurrencyTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
{
    [Theory]
    [InlineData(typeof(UserRole), false, false)]
    [InlineData(typeof(UserPermission), false, false)]
    [InlineData(typeof(RolePermission), false, false)]
    [InlineData(typeof(RolePermission), true, false)]
    [InlineData(typeof(UserRole), false, true)]
    [InlineData(typeof(UserPermission), false, true)]
    [InlineData(typeof(RolePermission), false, true)]
    [InlineData(typeof(RolePermission), true, true)]
    public Task Sync_OverlappingReplacements_LeavesOnlyTheLastSet(Type assignment, bool existingRole, bool priorSnapshot)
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
            var user = new Member { Email = "member@example.com" };
            Assert.True((await services.GetRequiredService<UserManager<Member>>().CreateAsync(user)).Succeeded);
            var firstStore = services.GetRequiredService<IRBACStore<Member>>();
            var secondStore = second.ServiceProvider.GetRequiredService<IRBACStore<Member>>();
            var db = services.GetRequiredService<BrowserAuthHost.Accounts>();
            var secondDb = second.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
            if (existingRole)
            {
                await firstStore.ChangeRolesAsync(user.Id, 42, ["reader"], RBACChange.Add);
            }

            Func<IRBACStore<Member>, string, Task> sync = assignment == typeof(UserRole)
                ? (store, name) => store.ChangeRolesAsync(user.Id, 42, [name], RBACChange.Sync)
                : assignment == typeof(UserPermission)
                    ? (store, name) => store.ChangePermissionsAsync(user.Id, 42, [name], RBACChange.Sync)
                    : (store, name) => store.ChangeRolePermissionsAsync("reader", [name], RBACChange.Sync);

            await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
            await sync(firstStore, "first");
            Assert.Same(transaction, db.Database.CurrentTransaction);
            await secondDb.Database.OpenConnectionAsync(cancellation);
            await using var otherTransaction = priorSnapshot ? await secondDb.Database.BeginTransactionAsync(cancellation) : null;
            if (priorSnapshot)
            {
                await secondStore.GetAsync(user.Id, 42);
            }

            var replacement = sync(secondStore, "second");
            await transaction.CommitAsync(cancellation);
            await replacement;
            if (otherTransaction is not null)
            {
                await otherTransaction.CommitAsync(cancellation);
            }

            if (assignment == typeof(RolePermission) && !existingRole)
            {
                await firstStore.ChangeRolesAsync(user.Id, 42, ["reader"], RBACChange.Add);
            }

            var grants = await firstStore.GetAsync(user.Id, 42);
            Assert.Equal("second", Assert.Single(assignment == typeof(UserRole) ? grants.Roles : grants.Permissions));
        });

    private sealed class Member : Authenticatable;
}

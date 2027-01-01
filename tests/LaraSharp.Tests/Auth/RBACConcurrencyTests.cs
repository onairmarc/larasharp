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
    public enum Target { UserRoles, UserPermissions, NewRole, ExistingRole }

    [Theory]
    [InlineData(Target.UserRoles, false)]
    [InlineData(Target.UserPermissions, false)]
    [InlineData(Target.NewRole, false)]
    [InlineData(Target.ExistingRole, false)]
    [InlineData(Target.UserRoles, true)]
    [InlineData(Target.UserPermissions, true)]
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
            var user = new Member { Email = "member@example.com" };
            Assert.True((await services.GetRequiredService<UserManager<Member>>().CreateAsync(user)).Succeeded);
            var firstStore = services.GetRequiredService<IRBACStore<Member>>();
            var secondStore = second.ServiceProvider.GetRequiredService<IRBACStore<Member>>();
            var db = services.GetRequiredService<BrowserAuthHost.Accounts>();
            var secondDb = second.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
            if (target == Target.ExistingRole)
            {
                await firstStore.ChangeRolesAsync(user.Id, 42, ["reader"], RBACChange.Add);
            }

            Task SyncAsync(IRBACStore<Member> store, params string[] names) => target switch
            {
                Target.UserRoles => store.ChangeRolesAsync(user.Id, 42, names, RBACChange.Sync),
                Target.UserPermissions => store.ChangePermissionsAsync(user.Id, 42, names, RBACChange.Sync),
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
                await secondStore.GetAsync(user.Id, 42);
            }

            var replacement = SyncAsync(secondStore, "second", "shared");
            await transaction.CommitAsync(cancellation);
            await replacement;
            if (otherTransaction is not null)
            {
                await otherTransaction.CommitAsync(cancellation);
            }

            if (target == Target.NewRole)
            {
                await firstStore.ChangeRolesAsync(user.Id, 42, ["reader"], RBACChange.Add);
            }

            var grants = await firstStore.GetAsync(user.Id, 42);
            var actual = target == Target.UserRoles ? grants.Roles : grants.Permissions;
            Assert.Equal(["second", "shared"], actual.Order(StringComparer.Ordinal));
        });

    private sealed class Member : Authenticatable;
}

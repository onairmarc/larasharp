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

            var replacement = SyncAsync(secondStore, "second", "shared");
            await transaction.CommitAsync(cancellation);
            await replacement;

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

    private sealed class Member : Authenticatable;
}
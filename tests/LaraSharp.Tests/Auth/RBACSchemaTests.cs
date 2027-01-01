using LaraSharp.Auth;
using LaraSharp.Auth.Database.Migrations;
using LaraSharp.Auth.RBAC;
using LaraSharp.Database.Migrations;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class RBACSchemaTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
{
    [Fact]
    public Task WithRBAC_ExistingUsers_AddsScopedGrantsAndRollsBackIndependently()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var cancellation = TestContext.Current.CancellationToken;
            await using var app = await Application.Configure([])
                .WithDatabase<BrowserAuthHost.Accounts>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithAuthentication<Member>()
                .WithRBAC()
                .BuildAsync();
            await using var scope = app.NativeApp.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<BrowserAuthHost.Accounts>();
            foreach (var model in new[] { db.Model, db.GetService<IDesignTimeModel>().Model })
            foreach (var assignment in new[] { typeof(UserRole), typeof(UserPermission) })
            {
                var entity = model.FindEntityType(assignment);
                Assert.NotNull(entity);
                var owner = Assert.Single(entity.GetForeignKeys(), key => key.PrincipalEntityType.ClrType == typeof(Member));
                Assert.Equal(nameof(UserRole.UserId), Assert.Single(owner.Properties).Name);
                Assert.Equal(DeleteBehavior.Cascade, owner.DeleteBehavior);
            }

            var initial = new MigrationRunner(db, new MigrationRegistry([CreateUsers.Registration]));
            Assert.Equal(1, await initial.MigrateAsync(cancellation));
            var user = new Member { Email = "member@example.com" };
            Assert.True((await services.GetRequiredService<UserManager<Member>>().CreateAsync(user)).Succeeded);
            const string tables = "SELECT table_name AS Value FROM information_schema.tables WHERE table_schema = DATABASE() ORDER BY table_name";
            var original = await db.Database.SqlQueryRaw<string>(tables).ToArrayAsync(cancellation);
            var runner = services.GetRequiredService<MigrationRunner>();
            Assert.Equal(1, await runner.MigrateAsync(cancellation));
            Assert.Equal(0, await runner.MigrateAsync(cancellation));

            var store = services.GetRequiredService<IRBACStore<Member>>();
            await store.ChangeRolePermissionsAsync("reader", ["notes.read"], RBACChange.Add);
            await store.ChangeRolesAsync(user.Id, 42, ["reader"], RBACChange.Add);
            await store.ChangePermissionsAsync(user.Id, null, ["export", "Export"], RBACChange.Add);
            db.ChangeTracker.Clear();
            await store.ChangePermissionsAsync(user.Id, null, ["export"], RBACChange.Add);
            Assert.Single(db.ChangeTracker.Entries<UserPermission>());
            await store.ChangePermissionsAsync(user.Id, null, ["Export"], RBACChange.Remove);
            Assert.Equal("notes.read", Assert.Single((await store.GetAsync(user.Id, 42)).Permissions));
            Assert.Equal("export", Assert.Single((await store.GetAsync(user.Id, null)).Permissions));
            Assert.Empty((await store.GetAsync(user.Id, 43)).Permissions);
            await store.ChangePermissionsAsync(user.Id, null, [], RBACChange.Sync);
            Assert.Empty((await store.GetAsync(user.Id, null)).Permissions);

            Assert.Equal(1, await runner.RollbackAsync(cancellation));
            Assert.Equal(original, await db.Database.SqlQueryRaw<string>(tables).ToArrayAsync(cancellation));
            Assert.True(await db.Set<Member>().AnyAsync(member => member.Id == user.Id, cancellation));
        });

    private sealed class Member : Authenticatable;
}

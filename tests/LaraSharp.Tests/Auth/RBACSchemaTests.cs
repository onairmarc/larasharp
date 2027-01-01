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
            await Assert.ThrowsAsync<ArgumentException>(() => store.ChangeRolePermissionsAsync("reader ", ["notes.read"], RBACChange.Add));
            await Assert.ThrowsAsync<ArgumentException>(() => store.ChangeRolesAsync(user.Id, 42, ["reader "], RBACChange.Add));
            await Assert.ThrowsAsync<ArgumentException>(() => store.ChangePermissionsAsync(user.Id, null, ["notes.read "], RBACChange.Add));
            await Assert.ThrowsAsync<ArgumentException>(() => store.ChangeRolePermissionsAsync("reader", ["notes.read "], RBACChange.Add));
            await Assert.ThrowsAsync<ArgumentException>(() => store.ChangeRolePermissionsAsync("missing", ["notes.read "], RBACChange.Remove));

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

            await store.ChangeRolesAsync(user.Id, null, ["reader"], RBACChange.Add);
            await store.ChangeRolesAsync(user.Id, 43, ["editor"], RBACChange.Add);
            await store.ChangeRolesAsync(user.Id, 42, ["editor"], RBACChange.Sync);
            Assert.Equal("editor", Assert.Single((await store.GetAsync(user.Id, 42)).Roles));
            Assert.Equal("reader", Assert.Single((await store.GetAsync(user.Id, null)).Roles));
            Assert.Equal("editor", Assert.Single((await store.GetAsync(user.Id, 43)).Roles));

            await store.ChangeRolesAsync(user.Id, 42, [], RBACChange.Sync);
            Assert.Empty((await store.GetAsync(user.Id, 42)).Roles);
            Assert.Equal("reader", Assert.Single((await store.GetAsync(user.Id, null)).Roles));
            Assert.Equal("editor", Assert.Single((await store.GetAsync(user.Id, 43)).Roles));

            Assert.Equal(1, await runner.RollbackAsync(cancellation));
            Assert.Equal(original, await db.Database.SqlQueryRaw<string>(tables).ToArrayAsync(cancellation));
            Assert.True(await db.Set<Member>().AnyAsync(member => member.Id == user.Id, cancellation));
        });

    [Fact]
    public Task WithRBAC_DeleteUserRoleAndPermission_CascadesOnlyDependentAssignments()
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
            await services.GetRequiredService<MigrationRunner>().MigrateAsync(cancellation);
            var db = services.GetRequiredService<BrowserAuthHost.Accounts>();
            var users = services.GetRequiredService<UserManager<Member>>();
            var store = services.GetRequiredService<IRBACStore<Member>>();
            var removed = new Member { Email = "removed@example.com" };
            var survivor = new Member { Email = "survivor@example.com" };
            foreach (var user in new[] { removed, survivor })
            {
                Assert.True((await users.CreateAsync(user)).Succeeded);
                await store.ChangeRolesAsync(user.Id, 42, ["reader", "editor"], RBACChange.Add);
                await store.ChangePermissionsAsync(user.Id, null, ["read", "edit"], RBACChange.Add);
            }
            await store.ChangeRolePermissionsAsync("reader", ["read"], RBACChange.Add);
            await store.ChangeRolePermissionsAsync("editor", ["read", "edit"], RBACChange.Add);
            db.ChangeTracker.Clear();
            Assert.Equal(4, await db.Set<UserRole>().CountAsync(cancellation));
            Assert.Equal(4, await db.Set<UserPermission>().CountAsync(cancellation));
            Assert.Equal(3, await db.Set<RolePermission>().CountAsync(cancellation));

            Assert.Equal(1, await db.Set<Member>().Where(user => user.Id == removed.Id).ExecuteDeleteAsync(cancellation));
            Assert.False(await db.Set<UserRole>().AnyAsync(link => link.UserId == removed.Id, cancellation));
            Assert.False(await db.Set<UserPermission>().AnyAsync(link => link.UserId == removed.Id, cancellation));
            Assert.Equal(2, await db.Set<UserRole>().CountAsync(link => link.UserId == survivor.Id, cancellation));
            Assert.Equal(2, await db.Set<UserPermission>().CountAsync(link => link.UserId == survivor.Id, cancellation));

            Assert.Equal(1, await db.Set<Role>().Where(role => role.Name == "reader").ExecuteDeleteAsync(cancellation));
            Assert.Single(await db.Set<UserRole>().ToArrayAsync(cancellation));
            Assert.Equal(2, await db.Set<RolePermission>().CountAsync(cancellation));
            Assert.Equal("editor", Assert.Single((await store.GetAsync(survivor.Id, 42)).Roles));

            Assert.Equal(1, await db.Set<Permission>().Where(permission => permission.Name == "read").ExecuteDeleteAsync(cancellation));
            Assert.Single(await db.Set<UserPermission>().ToArrayAsync(cancellation));
            Assert.Single(await db.Set<RolePermission>().ToArrayAsync(cancellation));
            Assert.Equal("edit", Assert.Single((await store.GetAsync(survivor.Id, null)).Permissions));
            Assert.Equal("edit", Assert.Single((await store.GetAsync(survivor.Id, 42)).Permissions));
        });

    private sealed class Member : Authenticatable;
}

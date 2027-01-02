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
            foreach (var (assignment, principalType, property) in new[]
                     {
                         (typeof(UserRole), typeof(Member), nameof(UserRole.UserId)),
                         (typeof(ServiceAccountRole), typeof(ServiceAccount), nameof(ServiceAccountRole.ServiceAccountId))
                     })
            {
                var entity = model.FindEntityType(assignment);
                Assert.NotNull(entity);
                var owner = Assert.Single(entity.GetForeignKeys(), key => key.PrincipalEntityType.ClrType == principalType);
                Assert.Equal(property, Assert.Single(owner.Properties).Name);
                Assert.Equal(DeleteBehavior.Cascade, owner.DeleteBehavior);
            }

            var initial = new MigrationRunner(db, new MigrationRegistry([CreateUsers.Registration]));
            Assert.Equal(1, await initial.MigrateAsync(cancellation));
            var user = new Member { Email = "member@example.com" };
            Assert.True((await services.GetRequiredService<UserManager<Member>>().CreateAsync(user)).Succeeded);
            const string tables = "SELECT table_name AS Value FROM information_schema.tables WHERE table_schema = DATABASE() ORDER BY table_name";
            var original = await db.Database.SqlQueryRaw<string>(tables).ToArrayAsync(cancellation);
            var runner = services.GetRequiredService<MigrationRunner>();
            Assert.Equal(2, await runner.MigrateAsync(cancellation));
            Assert.Equal(0, await runner.MigrateAsync(cancellation));
            var migrated = await db.Database.SqlQueryRaw<string>(tables).ToArrayAsync(cancellation);
            var expected = original.Concat(["service_accounts", "roles", "permissions", "role_user", "role_service_account", "permission_role"]);
            Assert.Equal(expected.Order(StringComparer.Ordinal), migrated.Order(StringComparer.Ordinal));

            var store = services.GetRequiredService<IRBACStore>();
            var principal = new PrincipalId(user.Id);
            await store.ChangeRolePermissionsAsync("reader", ["notes.read"], RBACChange.Add);
            await store.ChangeRolesAsync(principal, 42, ["reader"], RBACChange.Add);
            await Assert.ThrowsAsync<ArgumentException>(() => store.ChangeRolePermissionsAsync("reader ", ["notes.read"], RBACChange.Add));
            await Assert.ThrowsAsync<ArgumentException>(() => store.ChangeRolesAsync(principal, 42, ["reader "], RBACChange.Add));
            await Assert.ThrowsAsync<ArgumentException>(() => store.ChangeRolePermissionsAsync("reader", ["notes.read "], RBACChange.Add));
            await Assert.ThrowsAsync<ArgumentException>(() => store.ChangeRolePermissionsAsync("missing", ["notes.read "], RBACChange.Remove));

            await store.ChangeRolesAsync(principal, null, ["export", "Export"], RBACChange.Add);
            db.ChangeTracker.Clear();
            await store.ChangeRolesAsync(principal, null, ["export"], RBACChange.Add);
            Assert.Single(db.ChangeTracker.Entries<UserRole>());
            await store.ChangeRolesAsync(principal, null, ["Export"], RBACChange.Remove);
            Assert.Equal("notes.read", Assert.Single((await store.GetAsync(principal, 42)).Permissions));
            Assert.Equal("export", Assert.Single((await store.GetAsync(principal, null)).Roles));
            Assert.Empty((await store.GetAsync(principal, 43)).Permissions);
            await store.ChangeRolePermissionsAsync("reader", ["notes.write", "notes.share"], RBACChange.Add);
            db.ChangeTracker.Clear();
            await store.ChangeRolePermissionsAsync("reader", ["notes.share", "notes.read"], RBACChange.Add);
            var tracked = db.ChangeTracker.Entries<RolePermission>().Select(entry => entry.Entity.Permission.Name);
            Assert.Equal(["notes.read", "notes.share"], tracked.Order(StringComparer.Ordinal));
            Assert.Equal(["notes.read", "notes.share", "notes.write"], (await store.GetAsync(principal, 42)).Permissions.Order(StringComparer.Ordinal));
            await store.ChangeRolesAsync(principal, null, [], RBACChange.Sync);
            Assert.Empty((await store.GetAsync(principal, null)).Roles);

            await store.ChangeRolesAsync(principal, null, ["reader"], RBACChange.Add);
            await store.ChangeRolesAsync(principal, 43, ["editor"], RBACChange.Add);
            await store.ChangeRolesAsync(principal, 42, ["editor"], RBACChange.Sync);
            Assert.Equal("editor", Assert.Single((await store.GetAsync(principal, 42)).Roles));
            Assert.Equal("reader", Assert.Single((await store.GetAsync(principal, null)).Roles));
            Assert.Equal("editor", Assert.Single((await store.GetAsync(principal, 43)).Roles));

            await store.ChangeRolesAsync(principal, 42, [], RBACChange.Sync);
            Assert.Empty((await store.GetAsync(principal, 42)).Roles);
            Assert.Equal("reader", Assert.Single((await store.GetAsync(principal, null)).Roles));
            Assert.Equal("editor", Assert.Single((await store.GetAsync(principal, 43)).Roles));

            Assert.Equal(2, await runner.RollbackAsync(cancellation));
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
            var store = services.GetRequiredService<IRBACStore>();
            var removed = new Member { Email = "removed@example.com" };
            var survivor = new Member { Email = "survivor@example.com" };

            foreach (var user in new[] { removed, survivor })
            {
                Assert.True((await users.CreateAsync(user)).Succeeded);
                await store.ChangeRolesAsync(new PrincipalId(user.Id), 42, ["reader", "editor"], RBACChange.Add);
            }

            var account = new ServiceAccount { Id = removed.Id, Name = "Importer" };
            db.Add(account);
            await db.SaveChangesAsync(cancellation);
            var importer = new PrincipalId(account.Id, IsServiceAccount: true);
            await store.ChangeRolesAsync(importer, 42, ["reader"], RBACChange.Add);
            await store.ChangeRolePermissionsAsync("reader", ["read"], RBACChange.Add);
            await store.ChangeRolePermissionsAsync("editor", ["read", "edit"], RBACChange.Add);
            db.ChangeTracker.Clear();
            Assert.Equal(4, await db.Set<UserRole>().CountAsync(cancellation));
            Assert.Single(await db.Set<ServiceAccountRole>().ToArrayAsync(cancellation));
            Assert.Equal(3, await db.Set<RolePermission>().CountAsync(cancellation));
            Assert.Equal("read", Assert.Single((await store.GetAsync(importer, 42)).Permissions));

            Assert.Equal(1, await db.Set<Member>().Where(user => user.Id == removed.Id).ExecuteDeleteAsync(cancellation));
            Assert.False(await db.Set<UserRole>().AnyAsync(link => link.UserId == removed.Id, cancellation));
            Assert.Equal(2, await db.Set<UserRole>().CountAsync(link => link.UserId == survivor.Id, cancellation));
            Assert.Equal("reader", Assert.Single((await store.GetAsync(importer, 42)).Roles));
            Assert.Equal(1, await db.Set<ServiceAccount>().Where(item => item.Id == account.Id).ExecuteDeleteAsync(cancellation));
            Assert.False(await db.Set<ServiceAccountRole>().AnyAsync(cancellation));

            Assert.Equal(1, await db.Set<Role>().Where(role => role.Name == "reader").ExecuteDeleteAsync(cancellation));
            Assert.Single(await db.Set<UserRole>().ToArrayAsync(cancellation));
            Assert.Equal(2, await db.Set<RolePermission>().CountAsync(cancellation));
            var principal = new PrincipalId(survivor.Id);
            Assert.Equal("editor", Assert.Single((await store.GetAsync(principal, 42)).Roles));

            Assert.Equal(1, await db.Set<Permission>().Where(permission => permission.Name == "read").ExecuteDeleteAsync(cancellation));
            Assert.Single(await db.Set<RolePermission>().ToArrayAsync(cancellation));
            Assert.Empty((await store.GetAsync(principal, null)).Permissions);
            Assert.Equal("edit", Assert.Single((await store.GetAsync(principal, 42)).Permissions));
        });

    private sealed class Member : Authenticatable;
}

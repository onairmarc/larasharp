using System.Net;
using System.Net.Http.Json;
using LaraSharp.Auth;
using LaraSharp.Auth.Access;
using LaraSharp.Auth.RBAC;
using LaraSharp.Database.Migrations;
using LaraSharp.ExampleApp.Models;
using LaraSharp.ExampleApp.Routes;
using LaraSharp.ExamplePackage.Models;
using LaraSharp.ExamplePackage.Providers;
using LaraSharp.Routing;
using LaraSharp.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class AuthorizationIntegrationTests
{
    private sealed class Member : Authenticatable
    {
        public bool CanExport { get; init; }
    }

    [Fact]
    public async Task WithAuthorization_CustomAccount_UsesTheSelectedUserType()
    {
        var builder = Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(defaultConnectionString: "Data Source=:memory:")
            .WithAuthentication<Member>();

        Assert.Throws<InvalidOperationException>(() => builder.WithAuthorization(options => options.AddGate("export", _ => true)));
        await using var app = await builder
            .WithAuthorization<Member>(options => options.AddGate("preview", _ => true))
            .WithAuthorization<Member>(options => options.AddGate("export", member => member.CanExport))
            .BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var gate = scope.ServiceProvider.GetRequiredService<IGate<Member>>();

        Assert.Same(gate, scope.ServiceProvider.GetRequiredService<IGate>());
        Assert.True(await gate.ForUser(new Member()).AllowsAsync("preview"));
        Assert.True(await gate.ForUser(new Member { CanExport = true }).AllowsAsync("export"));
        Assert.False(await gate.ForUser(new Member()).AllowsAsync("export"));
    }

    [Fact]
    public async Task WithAuthorization_CallbackFails_PreventsBuildingWithPartialRules()
    {
        var builder = Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(defaultConnectionString: "Data Source=:memory:")
            .WithAuthentication();

        var failure = Assert.Throws<ArgumentException>(() => builder.WithAuthorization(options =>
        {
            options.Before((_, _, _) => true);

            throw new ArgumentException("Invalid authorization rules.");
        }));

        var retry = Assert.Throws<InvalidOperationException>(() => builder.WithAuthorization(_ =>
        {
        }));
        var build = await Assert.ThrowsAsync<InvalidOperationException>(builder.BuildAsync);
        Assert.Same(failure, retry.GetBaseException());
        Assert.Same(failure, build.GetBaseException());
    }

    [Fact]
    public async Task WithRBAC_ApplicationManagedSchema_KeepsModelsAndRejectsDuplicateRegistration()
    {
        var builder = Application.Configure([]).WithDatabase<BrowserAuthHost.Accounts>(defaultConnectionString: "Data Source=:memory:");
        Assert.Throws<InvalidOperationException>(() => builder.WithRBAC());
        Assert.Throws<InvalidOperationException>(() => builder.WithAuthorization(_ =>
        {
        }));
        builder.WithAuthentication().WithRBAC(options => options.RegisterMigrations = false);
        Assert.Throws<InvalidOperationException>(() => builder.WithRBAC());
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        Assert.Single(scope.ServiceProvider.GetRequiredService<MigrationRegistry>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>().Model.FindEntityType(typeof(Permission)));
    }

    [Fact]
    public async Task RequireCan_ExplicitGateDenies_DoesNotFallBackToMatchingPermission()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder
            .WithRBAC()
            .WithAuthorization(options => options.AddGate("reports.list", user => user.EmailVerifiedAt.HasValue))
            .WithRoutes<ProtectedRoutes>());
        await using var scope = host.Services.CreateAsyncScope();
        var access = scope.ServiceProvider.GetRequiredService<IRBAC>();
        await access.ForRole("reader").SyncPermissionsAsync("reports.read", "reports.list");
        await access.For(new User { Id = 1 }).AssignRoleAsync("reader");
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var response = await host.SendAsync("/reports");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task WithRBAC_ExternalStore_UsesRegisteredServiceWithoutDatabaseArtifacts()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder
            .AddScoped<IRBACStore, ExternalStore>()
            .WithRBAC(options => options.UseDatabaseStore = false)
            .WithRoutes<ProtectedRoutes>());
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        Assert.Same(services.GetRequiredService<IRBAC>(), services.GetRequiredService<IAccess>());
        Assert.IsType<ExternalStore>(services.GetRequiredService<IRBACStore>());
        Assert.Null(services.GetRequiredService<BrowserAuthHost.Accounts>().Model.FindEntityType(typeof(Role)));
        Assert.Single(services.GetRequiredService<MigrationRegistry>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var response = await host.SendAsync("/external");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AssignRoleAsync_PendingChanges_LeavesTheSharedContextUntouched()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithRBAC());
        await using var scope = host.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BrowserAuthHost.Accounts>();
        var account = new ServiceAccount { Name = "Unsaved" };
        database.Add(account);
        var access = scope.ServiceProvider.GetRequiredService<IRBAC>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => access.For(new User { Id = 1 }).AssignRoleAsync("editor"));
        Assert.True(database.ChangeTracker.HasChanges());
        Assert.Equal(0, account.Id);
    }

    [Fact]
    public async Task HasPermissionAsync_SameRequest_RefreshesRoleAssignmentsAndPermissions()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithRBAC().WithRoutes<ProtectedRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var response = await host.SendAsync("/change", HttpMethod.Post);
        response.EnsureSuccessStatusCode();
        Assert.Equal("[false,true,true,false]", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task HasPermissionAsync_RolledBackGrant_DoesNotRemainCached()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithRBAC().WithRoutes<ProtectedRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var response = await host.SendAsync("/rollback", HttpMethod.Post);
        response.EnsureSuccessStatusCode();
        Assert.Equal("[true,false]", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RequirePermission_Session_ReflectsRoleChangesWithoutLogin(bool cacheGrants)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder
            .WithRBAC(options => options.CacheGrantsPerRequest = cacheGrants)
            .WithAuthorization(options => options.AddGate("reports.list", _ => true))
            .WithRoutes<ProtectedRoutes>());
        using var guest = await host.SendAsync("/reports");
        Assert.Equal(HttpStatusCode.Unauthorized, guest.StatusCode);
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var denied = await host.SendAsync("/reports");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        await using var scope = host.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IRBACStore>();
        await store.ChangeRolePermissionsAsync("reader", ["reports.read", "reports.list"], RBACChange.Add);
        await store.ChangeRolesAsync(new PrincipalId(1), 42, ["reader"], RBACChange.Add);
        using var wrongTeam = await host.SendAsync("/reports");
        Assert.Equal(HttpStatusCode.Forbidden, wrongTeam.StatusCode);
        await store.ChangeRolesAsync(new PrincipalId(1), null, ["reader"], RBACChange.Add);
        using var allowed = await host.SendAsync("/reports");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await store.ChangeRolePermissionsAsync("reader", ["reports.read"], RBACChange.Sync);
        using var revoked = await host.SendAsync("/reports");
        Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
    }

    [Fact]
    public async Task RequireApiAuth_TokenAndUserGrants_MustBothAllow()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRBAC().WithRoutes<ProtectedRoutes>());
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var user = new User { Id = 1 };
        var token = await tokens.CreateTokenAsync(user, "phone", ["reports.read"], cancellationToken: TestContext.Current.CancellationToken);
        var limited = await tokens.CreateTokenAsync(user, "other", ["reports.write"], cancellationToken: TestContext.Current.CancellationToken);
        using var denied = await host.SendBearerAsync("/export", token.PlainTextToken);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var access = scope.ServiceProvider.GetRequiredService<IRBAC>();
        await access.ForRole("reader").GivePermissionAsync("reports.read");
        await access.For(user).AssignRoleAsync("reader");
        using var forbidden = await host.SendBearerAsync("/export", limited.PlainTextToken);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var allowed = await host.SendBearerAsync("/export", token.PlainTextToken);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await access.For(user).RemoveRoleAsync("reader");
        using var revoked = await host.SendBearerAsync("/export", token.PlainTextToken);
        Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
    }

    [Fact]
    public async Task RequirePermission_ServiceToken_UsesOnlyItsOwnersRolesAndAllowedPermissions()
    {
        var ct = TestContext.Current.CancellationToken;
        var commands = 0;
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
        {
            builder.NativeBuilder.Services.ConfigureDbContext<BrowserAuthHost.Accounts>(options =>
                options.LogTo(_ => Interlocked.Increment(ref commands), [RelationalEventId.CommandExecuted]));
            builder.WithRBAC().WithApiTokens().WithRoutes<ProtectedRoutes>();
        });
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var access = scope.ServiceProvider.GetRequiredService<IRBAC>();
        var account = await scope.ServiceProvider.GetRequiredService<ServiceAccounts>().CreateAsync("Reporter", ct);
        var user = new User { Id = 1 };
        Assert.Equal(user.Id, account.Id);
        await access.ForRole("reader").GivePermissionAsync("reports.read");
        await access.For(user).AssignRoleAsync("reader");
        var personal = await tokens.CreateTokenAsync(user, "Human", cancellationToken: ct);
        var all = await tokens.CreateTokenAsync(account, "All", cancellationToken: ct);
        var limited = await tokens.CreateTokenAsync(account, "Limited", ["reports.write"], cancellationToken: ct);

        using var unrelated = await host.SendBearerAsync("/export", all.PlainTextToken);
        Assert.Equal(HttpStatusCode.Forbidden, unrelated.StatusCode);
        await access.For(account).AssignRoleAsync("reader");
        commands = 0;
        using var allowed = await host.SendBearerAsync("/export", all.PlainTextToken);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        // One token and owner read, one usage update, and one grant lookup.
        Assert.Equal(3, commands);
        commands = 0;
        using var restricted = await host.SendBearerAsync("/export", limited.PlainTextToken);
        Assert.Equal(HttpStatusCode.Forbidden, restricted.StatusCode);
        Assert.Equal(2, commands);
        using var service = await host.SendBearerAsync("/service", all.PlainTextToken);
        Assert.Equal(HttpStatusCode.OK, service.StatusCode);
        using var wrongOwner = await host.SendBearerAsync("/service", personal.PlainTextToken);
        Assert.Equal(HttpStatusCode.Forbidden, wrongOwner.StatusCode);
        using var humanOnly = await host.SendBearerAsync("/human", all.PlainTextToken);
        Assert.Equal(HttpStatusCode.Forbidden, humanOnly.StatusCode);
        await access.For(account).SyncRolesAsync();
        using var revoked = await host.SendBearerAsync("/export", all.PlainTextToken);
        Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
        using var unaffected = await host.SendBearerAsync("/export", personal.PlainTextToken);
        Assert.Equal(HttpStatusCode.OK, unaffected.StatusCode);
    }

    [Theory]
    [InlineData("/bound")]
    [InlineData("/inferred/42")]
    public async Task RequireCan_BoundModel_AppliesPolicyBeforeHandler(string path)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder
            .WithRoutes<AccountRoutes>()
            .WithRoutes<BoundRoutes>());
        var routes = host.Services.GetServices<IRouteDefinition>().OfType<BoundRoutes>().Single();
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var hidden = await host.SendAsync(path, HttpMethod.Post, content: JsonContent.Create(new Widget { Quantity = 0 }));
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(0, routes.HandlerCalls);
        using var visible = await host.SendAsync(path, HttpMethod.Post, content: JsonContent.Create(new Widget { Quantity = 1 }));
        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
        Assert.Equal(1, routes.HandlerCalls);
    }

    [Fact]
    public async Task AuthorizeAsync_DiscoveredPolicies_KeepResourceDenialsAndStatus()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder
            .WithProvider<ExamplePackageServiceProvider>()
            .WithRoutes<AccountRoutes>()
            .WithRoutes<ProtectedRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var hidden = await host.SendAsync("/widgets/0");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using var visible = await host.SendAsync("/widgets/1");
        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);

        await using var scope = host.Services.CreateAsyncScope();
        var gate = scope.ServiceProvider.GetRequiredService<IGate<User>>();
        var note = new PackageNote { Text = "example" };
        Assert.False(await gate.ForUser(new User()).AllowsAsync(Ability.View, note));
        var verified = gate.ForUser(new User { EmailVerifiedAt = DateTime.UtcNow });
        Assert.True(await verified.AllowsAsync(Ability.View, note));
        Assert.False(await verified.AllowsAsync(Ability.View, new PackageNote { Text = " \t " }));
    }

    private sealed class ExternalStore : IRBACStore
    {
        public Task<RBACGrants> GetAsync(PrincipalId principal, long? teamId)
            => Task.FromResult(new RBACGrants(new HashSet<string>(), new HashSet<string> { "external.read" }));

        public Task ChangeRolesAsync(PrincipalId principal, long? teamId, IReadOnlyCollection<string> names, RBACChange change)
            => throw new NotSupportedException();

        public Task ChangeRolePermissionsAsync(string role, IReadOnlyCollection<string> names, RBACChange change)
            => throw new NotSupportedException();
    }

    public sealed class BoundRoutes : IRouteDefinition
    {
        private int _handlerCalls;

        public int HandlerCalls
            => Volatile.Read(ref _handlerCalls);

        public void Map(Router routes)
        {
            routes.Post("/bound", (Widget widget) =>
            {
                Interlocked.Increment(ref _handlerCalls);

                return widget.Name;
            }).RequireCan<Widget>(Ability.View, "widget");
            routes.Post("/inferred/{id:long}", (long id, Widget item) =>
            {
                Interlocked.Increment(ref _handlerCalls);

                return new { id, item.Name };
            }).RequireCan<Widget>(Ability.View);
        }
    }

    public sealed class ProtectedRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/external", () => "external").RequirePermission("external.read");
            routes.Get("/service", () => "service").RequireServiceAccount();
            routes.Get("/human", () => "human").RequireApiAuth().RequireUser();
            routes.Post("/rollback", async (BrowserAuthHost.Accounts db, IRBAC access, Auth<User> auth, CancellationToken token) =>
            {
                var selected = access.For((await auth.UserAsync())!);
                await using var transaction = await db.Database.BeginTransactionAsync(token);
                await access.ForRole("reader").GivePermissionAsync("read");
                await selected.AssignRoleAsync("reader");
                var granted = await access.HasPermissionAsync("read");
                await transaction.RollbackAsync(token);

                return new[] { granted, await access.HasPermissionAsync("read") };
            }).RequireApiAuth();
            routes.Post("/change", async (IRBAC access, Auth<User> auth) =>
            {
                var selected = access.For((await auth.UserAsync())!);
                var initial = await access.HasPermissionAsync("read");
                await access.ForRole("writer").GivePermissionAsync("read");
                await selected.AssignRoleAsync("writer");
                var assigned = await access.HasPermissionAsync("read");
                var reader = access.ForRole("reader");
                await reader.GivePermissionAsync("read");
                await selected.AssignRoleAsync("reader");
                await selected.RemoveRoleAsync("writer");
                var inherited = await access.HasPermissionAsync("read");
                await reader.RemovePermissionAsync("read");

                return new[] { initial, assigned, inherited, await access.HasPermissionAsync("read") };
            }).RequireApiAuth();
            routes.Get("/reports", () => "reports")
                .RequireApiAuth()
                .RequireAllPermissions("reports.read", "reports.list")
                .RequireCan("reports.list");
            routes.Get("/export", () => "export")
                .RequireApiAuth()
                .RequirePermission("reports.read");
            routes.Get("/widgets/{quantity:int}", async (int quantity, IGate gate) =>
            {
                await gate.AuthorizeAsync(Ability.View, new Widget { Quantity = quantity });

                return "widget";
            }).RequireApiAuth();
        }
    }
}

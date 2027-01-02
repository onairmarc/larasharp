using LaraSharp.Auth;
using LaraSharp.Auth.RBAC;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class RBACServiceTests
{
    [Fact]
    public async Task HasPermissionAsync_CurrentIdentityChanges_ReadsFreshGrantsForEachPrincipal()
    {
        PrincipalId? id = null;
        var store = new Store();
        var service = new RoleBasedAccess<User>(store, () => id);

        Assert.False(await service.HasPermissionAsync("write"));
        Assert.Empty(store.Reads);
        id = new PrincipalId(5);
        Assert.True(await service.HasPermissionAsync(Names.Write));
        store.Grants = new RBACGrants(new HashSet<string>(), new HashSet<string>());
        Assert.False(await service.HasPermissionAsync("write"));
        id = new PrincipalId(5, IsServiceAccount: true);
        Assert.False(await service.HasPermissionAsync("write"));
        Assert.Equal(new PrincipalId[] { new(5), new(5), new(5, true) }, store.Reads.Select(read => read.Principal));
    }

    [Theory]
    [InlineData("write", "read", true, true)]
    [InlineData("Write", "write", true, false)]
    [InlineData("Editor", "manager", false, false)]
    [InlineData("delete", "approve", false, false)]
    public async Task Checks_MultipleNames_MatchAnyOrAll(string firstPermission, string secondPermission, bool any, bool all)
    {
        var store = new Store();
        var service = new RoleBasedAccess<User>(store, () => new PrincipalId(1));
        PermissionName[] permissions = [firstPermission, secondPermission];

        Assert.Equal(any, await service.HasAnyPermissionAsync(permissions));
        Assert.Equal(all, await service.HasAllPermissionsAsync(permissions));
        Assert.Equal(2, store.Reads.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Checks_RestrictedToken_RequireMatchingGrantAndTokenPermission(bool isServiceAccount)
    {
        var principal = new PrincipalId(1, isServiceAccount);
        var store = new Store();
        var service = new RoleBasedAccess<User>(store, () => principal, new Tenant(7), name => name is "read" or "delete");

        Assert.False(await service.HasPermissionAsync("write"));
        Assert.False(await service.ForTeam(8).HasAnyPermissionAsync("write", "approve"));
        Assert.False(await service.ForCurrentTenant().HasAllPermissionsAsync("read", "write"));
        Assert.Empty(store.Reads);

        Assert.True(await service.HasPermissionAsync("read"));
        Assert.False(await service.HasPermissionAsync("delete"));
        Assert.False(await service.ForTeam(8).HasAnyPermissionAsync("write", "delete"));
        Assert.True(await service.ForTeam(8).HasAnyPermissionAsync("write", "read"));
        Assert.True(await service.ForTeam(8).HasAnyPermissionAsync("delete", "read"));
        Assert.Equal(5, store.Reads.Count);
    }

    [Fact]
    public async Task Checks_DefaultPermission_ThrowsOnlyWhenReached()
    {
        var service = new RoleBasedAccess<User>(new Store(), () => new PrincipalId(1), TokenAllows: _ => true);

        Assert.False(await service.HasAllPermissionsAsync("missing", default));
        Assert.True(await service.HasAnyPermissionAsync("read", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.HasAllPermissionsAsync("read", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.HasAnyPermissionAsync("missing", default));
    }

    [Fact]
    public async Task Checks_EmptyRequirements_DenyAccess()
    {
        var store = new Store();
        var service = new RoleBasedAccess<User>(store, () => new PrincipalId(1));

        Assert.False(await service.HasAllPermissionsAsync());
        Assert.False(await service.HasAnyPermissionAsync());
        Assert.Empty(store.Reads);
    }

    [Fact]
    public async Task ForCurrentTenant_ResolvedTenant_IsolatesScopedAndExplicitChecks()
    {
        var store = new Store();
        var principal = new PrincipalId(1);
        var service = new RoleBasedAccess<User>(store, () => principal, new Tenant(7));
        var tenant = service.ForCurrentTenant();

        Assert.True(await tenant.HasPermissionAsync(Names.Write));
        Assert.True(await service.ForTeam(8).HasPermissionAsync(Names.Write));
        Assert.True(await service.HasPermissionAsync(Names.Write));
        Assert.Throws<InvalidOperationException>(() => tenant.ForTeam(9));
        Assert.Throws<InvalidOperationException>(() => service.ForTeam(8).ForCurrentTenant());
        Assert.Equal(new (PrincipalId, long?)[] { (principal, 7), (principal, 8), (principal, null) }, store.Reads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ForCurrentTenant_NoTenant_RejectsScopeFallback(bool selectTeamFirst)
    {
        var store = new Store();
        var service = new RoleBasedAccess<User>(store, () => new PrincipalId(1));
        var access = new RoleBasedAccess<User>(store, () => new PrincipalId(1), new Tenant(null));
        var unresolved = (selectTeamFirst ? access.ForTeam(7) : access).ForCurrentTenant();

        Assert.False(await service.ForCurrentTenant().HasPermissionAsync("write"));
        Assert.False(await unresolved.HasPermissionAsync("write"));
        Assert.Throws<InvalidOperationException>(() => unresolved.ForTeam(7));
        Assert.Throws<InvalidOperationException>(() => unresolved.ForRole(Names.Editor));
        var selected = unresolved.For(new User { Id = 1 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => selected.AssignRoleAsync("Editor"));
        var account = unresolved.For(new ServiceAccount { Id = 1, Name = "Importer" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => account.AssignRoleAsync("Editor"));
        Assert.Throws<ArgumentOutOfRangeException>(() => service.ForTeam(0));
        Assert.Empty(store.Reads);
        Assert.Empty(store.Changes);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public async Task Access_NonpositiveId_DeniesChecksAndRejectsWrites(long id)
    {
        var store = new Store();
        var service = new RoleBasedAccess<User>(store, () => new PrincipalId(id));
        var selected = service.For(new User { Id = id });
        var account = service.For(new ServiceAccount { Id = id, Name = "Importer" });

        Assert.False(await service.HasPermissionAsync(Names.Write));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => selected.AssignRoleAsync(Names.Editor));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => account.AssignRoleAsync(Names.Editor));
        Assert.Empty(store.Reads);
        Assert.Empty(store.Changes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Changes_RoleAssignments_PreservePrincipalTeamAndDistinctNames(bool isServiceAccount)
    {
        var store = new Store();
        var team = new RoleBasedAccess<User>(store, () => new PrincipalId(1)).ForTeam(7);
        var access = isServiceAccount
            ? team.For(new ServiceAccount { Id = 2, Name = "Importer" })
            : team.For(new User { Id = 2 });

        await access.AssignRoleAsync(Names.Editor, "Editor");
        await access.RemoveRoleAsync("admin");
        await access.SyncRolesAsync();

        Assert.All(store.Changes, change =>
        {
            Assert.Equal(new PrincipalId(2, isServiceAccount), change.Principal);
            Assert.Equal(7, change.TeamId);
        });
        Assert.Equal(new[] { "Editor", "admin", null }, store.Changes.Select(change => change.Name));
        Assert.Equal(new[] { RBACChange.Add, RBACChange.Remove, RBACChange.Sync }, store.Changes.Select(change => change.Operation));
    }

    [Fact]
    public void For_UnconfiguredUserType_RejectsOwnerBeforeWritingRoles()
    {
        var store = new Store();
        IRBAC access = new RoleBasedAccess<User>(store, () => null);
        Assert.Throws<ArgumentException>("owner", () => access.For(new OtherUser { Id = 1 }));
        Assert.Empty(store.Changes);
    }

    [Fact]
    public async Task Changes_RolePermissions_RequireGlobalScope()
    {
        var store = new Store();
        var service = new RoleBasedAccess<User>(store, () => new PrincipalId(1));

        var editor = service.ForRole(Names.Editor);
        await editor.GivePermissionAsync(Names.Write);
        await editor.RemovePermissionAsync("read");
        await editor.SyncPermissionsAsync();
        Assert.Throws<InvalidOperationException>(() => service.ForTeam(2).ForRole(Names.Editor));

        Assert.All(store.Changes, change => Assert.Equal("Editor", change.Target));
        Assert.Equal(new[] { "write", "read", null }, store.Changes.Select(change => change.Name));
        Assert.Equal(new[] { RBACChange.Add, RBACChange.Remove, RBACChange.Sync }, store.Changes.Select(change => change.Operation));
    }

    [Fact]
    public void Names_InvalidValues_RejectMissingOrUndefinedNames()
    {
        Assert.Throws<ArgumentException>(() => new RoleName(" "));
        Assert.Throws<ArgumentException>(() => new PermissionName(""));
        Assert.Throws<ArgumentException>(() => new RoleName("reader "));
        Assert.Throws<ArgumentException>(() => new PermissionName("notes.read "));
        Assert.Throws<ArgumentOutOfRangeException>(() => (RoleName)(Names)99);
        Assert.Throws<ArgumentOutOfRangeException>(() => (PermissionName)Names.Alias);
        Assert.Throws<InvalidOperationException>(() => default(PermissionName).Value);
    }

    private enum Names
    {
        Editor,
        [RBACName("write")]
        Write,
        Read,
        Alias = Read
    }

    private sealed class OtherUser : Authenticatable;

    private sealed record Tenant(long? TenantId) : ITenantProvider;

    private sealed class Store : IRBACStore
    {
        public RBACGrants Grants { get; set; } = new(new HashSet<string> { "Editor", "manager" }, new HashSet<string> { "write", "read" });
        public List<(PrincipalId Principal, long? TeamId)> Reads { get; } = [];
        public List<(string Target, PrincipalId? Principal, long? TeamId, string? Name, RBACChange Operation)> Changes { get; } = [];

        public Task<RBACGrants> GetAsync(PrincipalId principal, long? teamId)
        {
            Reads.Add((principal, teamId));

            return Task.FromResult(Grants);
        }

        public Task ChangeRolesAsync(PrincipalId principal, long? teamId, IReadOnlyCollection<string> names, RBACChange change)
        {
            Changes.Add(("roles", principal, teamId, names.SingleOrDefault(), change));

            return Task.CompletedTask;
        }

        public Task ChangeRolePermissionsAsync(string role, IReadOnlyCollection<string> names, RBACChange change)
        {
            Changes.Add((role, null, null, names.SingleOrDefault(), change));

            return Task.CompletedTask;
        }
    }
}

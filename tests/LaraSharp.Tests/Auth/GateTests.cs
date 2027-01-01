using LaraSharp.Auth;
using LaraSharp.Auth.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class GateTests
{
    private readonly ServiceCollection _services = new();
    private readonly AuthorizationOptions<User> _options = new();

    [Fact]
    public async Task Authorize_InspectedResponse_EnforcesTheOriginalDecisionWithoutReevaluation()
    {
        var evaluations = 0;
        _options.AddGate("view", _ => AuthorizationResponse.DenyAsNotFound("Hidden"));
        _options.AddGate("list", _ => true);
        _options.Evaluated((_, _, _, _) => evaluations++);
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User());

        var allowed = await gate.InspectAsync("list");
        var denied = await gate.InspectAsync("view");

        Assert.Same(allowed, allowed.Authorize());
        var error = Assert.Throws<AuthorizationException>(() => denied.Authorize());
        Assert.Equal(StatusCodes.Status404NotFound, error.StatusCode);
        Assert.Equal("Hidden", error.Message);
        Assert.Equal(2, evaluations);
    }

    [Fact]
    public async Task ForUser_IndependentScopesAndUsers_ResolvesScopedPoliciesWithoutChangingTheOriginalUser()
    {
        _services.AddScoped<Editor>();
        _options.AddDiscoveredPolicy(typeof(Document), typeof(DocumentPolicy));
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider(validateScopes: true);
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var gate = first.ServiceProvider.GetRequiredService<IGate<User>>();
        Assert.Same(gate, first.ServiceProvider.GetRequiredService<IGate<User>>());
        var alice = new User { Id = 1 };
        first.ServiceProvider.GetRequiredService<Editor>().UserId = alice.Id;
        var editor = gate.ForUser(alice);

        Assert.True(await editor.AllowsAsync<Document>(Ability.Create));
        Assert.True(await editor.ForUser(new User { Id = 2 }).DeniesAsync<Document>(Ability.Create));
        Assert.True(await editor.AllowsAsync(CustomAbility.Publish, new Document(1)));
        Assert.True(await editor.DeniesAsync("publish", new Document(2)));
        Assert.True(await second.ServiceProvider.GetRequiredService<IGate<User>>().ForUser(alice).DeniesAsync("create", typeof(Document)));
    }

    [Theory]
    [InlineData("Create", false)]
    [InlineData("Publish", true)]
    [InlineData("Unknown", false)]
    [InlineData("Equals", true)]
    public async Task InspectAsync_MissingOrWrongActionShape_Denies(string name, bool classAction)
    {
        _services.AddScoped<Editor>();
        _options.AddPolicy<Document, DocumentPolicy>();
        _options.AddGate(name, _ => true);
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User());

        var response = classAction
            ? await gate.InspectAsync<Document>(name)
            : await gate.InspectAsync(name, new Document(0));

        Assert.True(response.Denied);
        Assert.Equal(StatusCodes.Status403Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AuthorizeAsync_ExplicitMappingWinsOverDiscovery_PreservesHiddenDenial(bool discoverFirst)
    {
        if (discoverFirst)
        {
            _options.AddDiscoveredPolicy(typeof(Document), typeof(DocumentPolicy));
        }

        _options.AddPolicy<Document, HiddenPolicy>();

        if (!discoverFirst)
        {
            _options.AddDiscoveredPolicy(typeof(Document), typeof(DocumentPolicy));
        }

        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User());

        var denial = await Assert.ThrowsAsync<AuthorizationException>(() => gate.AuthorizeAsync(Ability.View, new Document(1)));

        Assert.Equal(StatusCodes.Status404NotFound, denial.StatusCode);
        Assert.Equal("Hidden", denial.Message);
    }

    [Fact]
    public async Task AuthorizeAsync_RegistrationSnapshot_UsesConfiguredGateAndDeniesUnknownNames()
    {
        var observed = false;
        _options.AddGate("export", _ => AuthorizationResponse.Allow("Approved"));
        _options.Register(_services);
        _options.AddGate("late", _ => true);
        _options.Before((_, _, _) => false);
        _options.IncludingGuests.After((_, _, _, _) => true);
        _options.Evaluated((_, _, _, _) => observed = true);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User());

        Assert.Equal("Approved", (await gate.AuthorizeAsync("export")).Message);
        var denial = await Assert.ThrowsAsync<AuthorizationException>(() => gate.AuthorizeAsync("late"));
        Assert.Equal(StatusCodes.Status403Forbidden, denial.StatusCode);
        Assert.False(observed);
    }

    [Fact]
    public async Task AllowsAsync_Guest_OnlyCallsOptedInHandlers()
    {
        _services.AddScoped<Editor>();
        _options.AddPolicy<Document, DocumentPolicy>();
        _options.IncludingGuests.AddGate("public", user => user is null);
        _options.AddGate("private", (User user) => true);
        _options.Before((_, _, _) => true);
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var guest = provider.GetRequiredService<IGate<User>>().ForUser(null);

        Assert.True(await guest.AllowsAsync("public"));
        Assert.False(await guest.AllowsAsync("private"));
        Assert.True(await guest.AllowsAsync(Ability.View, new Document(1)));
        Assert.False(await guest.AllowsAsync(Ability.Create, typeof(Document)));
    }

    [Fact]
    public async Task IncludingGuests_Hooks_KeepTheirOrderAndObserveFinalDecisions()
    {
        var calls = new List<string>();
        _options.Before((_, _, _) => false);
        _options.IncludingGuests.Before((user, _, _) =>
        {
            calls.Add("before");

            return user is null ? null : false;
        });
        _options.After((_, _, _, _) => false);
        _options.IncludingGuests.After((user, _, _, response) =>
        {
            calls.Add("after");

            return user is null && response is null;
        });
        _options.Evaluated((_, _, _, _) => calls.Add("authenticated"));
        _options.IncludingGuests.Evaluated((_, _, _, response) => calls.Add(response.Allowed ? "allowed" : "denied"));
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>();

        Assert.True(await gate.ForUser(null).AllowsAsync("preview"));
        Assert.Equal(["before", "after", "allowed"], calls);
        calls.Clear();
        Assert.False(await gate.ForUser(new User()).AllowsAsync("preview"));
        Assert.Equal(["after", "authenticated", "denied"], calls);
    }

    [Theory]
    [InlineData(true, true, 0)]
    [InlineData(false, false, 0)]
    [InlineData(null, false, 1)]
    public async Task InspectAsync_BeforeDecision_ShortCircuitsChecksAndStillRunsAfter(bool? decision, bool expected, int checks)
    {
        var calls = 0;
        var observed = new List<AuthorizationResponse>();
        _options.Before((_, _, _) => decision);
        _options.AddGate("export", _ =>
        {
            calls++;

            return Task.FromResult(false);
        });
        _options.Evaluated((_, _, _, response) => observed.Add(response));
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User());

        var result = await gate.InspectAsync("export");

        Assert.Equal(expected, result.Allowed);
        Assert.Equal(checks, calls);
        Assert.Same(result, Assert.Single(observed));
    }

    [Fact]
    public async Task AllowsAsync_ServiceAccount_UsesSharedPoliciesWithoutInvokingUserOrGuestCallbacks()
    {
        var account = new ServiceAccount { Id = 1, Name = "Reporter" };
        var calls = 0;
        _options.IncludingGuests.Before((_, _, _) =>
        {
            calls++;

            return null;
        });
        _options.IncludingGuests.After((_, _, _, _) =>
        {
            calls++;

            return null;
        });
        _options.IncludingGuests.Evaluated((_, _, _, _) => calls++);
        _options.IncludingGuests.AddGate("export", _ => true);
        _options.AddDiscoveredPolicy(typeof(Document), typeof(SharedPolicy));
        _options.AddPolicy<string, PagePolicy>();
        var settings = _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        IGate<User> gate = new Gate<User>(provider, settings, () => Task.FromResult<IPrincipalIdentity?>(account));

        Assert.True(await gate.AllowsAsync<Document>(Ability.Create));
        Assert.True(await gate.AllowsAsync(Ability.View, new Document(1)));
        Assert.False(await gate.AllowsAsync(Ability.View, new Document(2)));
        Assert.False(await gate.AllowsAsync("view", "public"));
        Assert.False(await gate.AllowsAsync("export"));
        Assert.Equal(0, calls);

        var user = gate.ForUser(new User { Id = 2 });
        Assert.True(await user.AllowsAsync(Ability.View, new Document(2)));
        Assert.True(await gate.ForUser(null).AllowsAsync("view", "public"));
        Assert.False(await gate.ForUser(null).AllowsAsync(Ability.View, new Document(1)));
        Assert.True(await gate.AllowsAsync(Ability.View, new Document(1)));
    }

    [Fact]
    public async Task Register_CustomGate_DerivesChecksAndEnforcementFromOneDecision()
    {
        _services.AddScoped<IGate<User>, OwnerGate>();
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var guest = provider.GetRequiredService<IGate<User>>();
        var owner = guest.ForUser(new User { Id = 7 });
        var document = new Document(7);

        Assert.Same(guest, provider.GetRequiredService<IGate>());
        Assert.True(await owner.AllowsAsync(Ability.View, document));
        Assert.True(await guest.DeniesAsync(Ability.View, document));
        var denied = await Assert.ThrowsAsync<AuthorizationException>(() => guest.AuthorizeAsync(Ability.View, document));
        Assert.Equal(StatusCodes.Status404NotFound, denied.StatusCode);
    }

    [Fact]
    public async Task AuthorizeAsync_ReplacementResolver_ReceivesModelTypeAndSelectedUserFromTheCurrentScope()
    {
        _services.AddScoped<IPolicyResolver<User>, CustomResolver>();
        _options.AddPolicy<Document, HiddenPolicy>();
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var resolver = Assert.IsType<CustomResolver>(scope.ServiceProvider.GetRequiredService<IPolicyResolver<User>>());
        var user = new User();
        var gate = scope.ServiceProvider.GetRequiredService<IGate<User>>().ForUser(user);

        var response = await gate.AuthorizeAsync<Document>(Ability.Create);

        Assert.True(response.Allowed);
        Assert.Same(user, resolver.User);
        Assert.Same(typeof(Document), resolver.Resource);
        Assert.Equal("Create", resolver.Ability);
    }

    [Fact]
    public async Task InspectAsync_ResourceHook_CanDenyAnOtherwiseAllowedAction()
    {
        _options.AddPolicy<Document, OwnerPolicy>();
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User { Id = 1 });

        Assert.True(await gate.AllowsAsync(Ability.Create, typeof(Document)));
        Assert.True(await gate.AllowsAsync(Ability.View, new Document(1)));
        Assert.False(await gate.AllowsAsync(Ability.View, new Document(2)));
    }

    [Theory]
    [InlineData("view", "public", true)]
    [InlineData("view", "private", false)]
    [InlineData("View", "public", false)]
    public async Task AllowsAsync_StringResource_KeepsAbilityAndModelSeparateForGuests(string ability, string page, bool expected)
    {
        _options.AddPolicy<string, PagePolicy>();
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var guest = provider.GetRequiredService<IGate<User>>().ForUser(null);

        Assert.Equal(expected, await guest.AllowsAsync(ability, page));
    }

    [Fact]
    public void Register_TypedPolicyForAnotherModel_RejectsMapping()
    {
        _options.AddPolicy<string, ModeratedPolicy>();

        var error = Assert.Throws<InvalidOperationException>(() => _options.Register(_services));

        Assert.Contains(nameof(ModeratedPolicy), error.Message);
        Assert.Contains(typeof(Document).ToString(), error.Message);
        Assert.Contains(typeof(string).ToString(), error.Message);
    }

    [Fact]
    public async Task AllowsAsync_ProxyModel_UsesBasePolicyForClassAndInstanceActions()
    {
        _options.AddPolicy<Document, OwnerPolicy>();
        _options.After((_, _, _, _) => true);
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User { Id = 1 });

        Assert.True(await gate.AllowsAsync<DocumentProxy>(Ability.Create));
        Assert.True(await gate.AllowsAsync(Ability.View, new DocumentProxy(1)));
        Assert.False(await gate.AllowsAsync(Ability.View, new DocumentProxy(2)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InspectAsync_MultipleMappings_UsesOnlyTheNearestPolicy(bool proxy)
    {
        _options.AddPolicy<Document, OwnerPolicy>();
        _options.AddPolicy<RestrictedDocument, RestrictedPolicy>();
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User { Id = 1 });
        var document = proxy ? new DocumentProxy(1) : new RestrictedDocument(1);

        var result = await gate.InspectAsync(Ability.View, document);

        Assert.Equal(StatusCodes.Status404NotFound, result.StatusCode);
        Assert.True(await gate.DeniesAsync(Ability.Create, document.GetType()));
    }

    [Fact]
    public void Register_InvalidBeforeSignature_RejectsPolicy()
    {
        _options.AddPolicy<Document, InvalidHookPolicy>();
        Assert.Throws<InvalidOperationException>(() => _options.Register(_services));
    }

    [Fact]
    public async Task AllowsAsync_BeforeHook_OnlyDefersForCompletedNullDecision()
    {
        _options.AddPolicy<Document, DeferredPolicy>();
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User());

        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.AllowsAsync<Document>(Ability.Delete));
        Assert.True(await gate.AllowsAsync<Document>(Ability.Create));
    }

    private sealed class InvalidHookPolicy
    {
        public void BeforeAsync()
        {
        }
    }

    private sealed class DeferredPolicy
    {
        public Task<bool?>? BeforeAsync(User user, string ability)
            => ability == "Delete" ? null : Task.FromResult<bool?>(null);

        public bool Delete(User user)
            => true;
        public bool Create(User user)
            => true;
    }

    [Fact]
    public async Task InspectAsync_PolicyBefore_OnlyRunsWhenAnActionMatchesAndCanDefer()
    {
        _options.AddPolicy<Document, ModeratedPolicy>();
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User());
        var policy = provider.GetRequiredService<ModeratedPolicy>();

        Assert.True(await gate.DeniesAsync(Ability.Delete, new Document(1)));
        Assert.True(await gate.DeniesAsync("Before", typeof(Document)));
        Assert.True(await gate.DeniesAsync(Ability.Create, new Document(1)));
        Assert.Empty(policy.Abilities);
        Assert.True((await gate.AuthorizeAsync<Document>(Ability.Create)).Allowed);
        Assert.True(await gate.AllowsAsync(Ability.View, new Document(1)));
        Assert.Equal(["Create", "View"], policy.Abilities);
    }

    [Theory]
    [InlineData("unknown", true)]
    [InlineData("blocked", false)]
    [InlineData("permitted", true)]
    [InlineData("veto", false)]
    public async Task InspectAsync_DecisionHooks_OnlyFillMissingResultsAndNotifyObserversLast(string name, bool expected)
    {
        var observed = new List<AuthorizationResponse>();
        _options.Before(async (_, ability, _) =>
        {
            await Task.Yield();

            return ability == "veto" ? false : null;
        });
        _options.AddGate("blocked", _ => ValueTask.FromResult(false));
        _options.AddGate("permitted", _ => ValueTask.FromResult(AuthorizationResponse.Allow()));
        _options.Evaluated((_, _, _, response) => observed.Add(response));
        _options.After((_, _, _, response) => response?.Allowed != true);
        _options.After((_, _, _, _) => false);
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User());

        var result = await gate.InspectAsync(name);

        Assert.Equal(expected, result.Allowed);
        Assert.Same(result, Assert.Single(observed));
    }

    [Fact]
    public async Task InspectAsync_AfterFallback_FillsUnknownActionsAndPreservesPolicyDenial()
    {
        _options.AddPolicy<Document, HiddenPolicy>();
        _options.After((_, _, _, _) => true);
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider();
        var gate = provider.GetRequiredService<IGate<User>>().ForUser(new User());

        var document = new Document(1);
        Assert.True(await gate.AllowsAsync(Ability.Create, typeof(Document)));
        var result = await gate.InspectAsync(Ability.View, document);
        Assert.Equal(StatusCodes.Status404NotFound, result.StatusCode);
        Assert.Equal("Hidden", result.Message);
    }

    [Fact]
    public async Task AllowsAsync_ClassGate_UsesScopedDependenciesAndHonorsGuestAnnotations()
    {
        _services.AddScoped<Editor>();
        _options.AddGate<ExportGate>("export");
        _options.Register(_services);
        using var provider = _services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<Editor>().UserId = 7;
        var gate = scope.ServiceProvider.GetRequiredService<IGate<User>>();

        Assert.True(await gate.ForUser(new User { Id = 7 }).AllowsAsync("export"));
        Assert.True(await gate.ForUser(new User { Id = 8 }).DeniesAsync("export"));
        Assert.True(await gate.ForUser(null).DeniesAsync("export"));
    }

    private sealed class ExportGate(Editor editor)
    {
        public ValueTask<bool> CheckAsync(User user)
            => ValueTask.FromResult(user.Id == editor.UserId);
    }

    private sealed class OwnerGate(User? user = null) : IGate<User>
    {
        public IGate<User> ForUser(User? account)
            => new OwnerGate(account);

        public Task<AuthorizationResponse> InspectAsync(AbilityName ability, object? resource = null)
            => Task.FromResult(ability.Value == nameof(Ability.View) && resource is Document document && user?.Id == document.OwnerId
                ? AuthorizationResponse.Allow()
                : AuthorizationResponse.DenyAsNotFound());
    }

    private sealed class CustomResolver : IPolicyResolver<User>
    {
        public User? User { get; private set; }
        public object? Resource { get; private set; }
        public string? Ability { get; private set; }

        public Task<AuthorizationResponse?> ResolveAsync(User? user, AbilityName ability, object resource)
        {
            User = user;
            Resource = resource;
            Ability = ability.Value;

            return Task.FromResult<AuthorizationResponse?>(AuthorizationResponse.Allow());
        }
    }

    private sealed class OwnerPolicy : Policy<User, Document>
    {
        public bool? BeforeAsync(User user, string ability, Document document)
            => document.OwnerId == user.Id ? null : false;

        public bool View(User user, Document document)
            => true;
        public bool Create(User user)
            => true;
    }

    private sealed class PagePolicy : Policy<User, string>
    {
        public Task<bool?> BeforeAsync(User? user, string ability, string page)
            => Task.FromResult<bool?>(ability == "view" && page == "public" ? null : false);

        public bool View(User? user, string page)
            => page == "public";
    }

    private sealed class ModeratedPolicy : Policy<User, Document>
    {
        public List<string> Abilities { get; } = [];

        public ValueTask<bool?> BeforeAsync(User user, string ability)
        {
            Abilities.Add(ability);

            return ValueTask.FromResult<bool?>(ability == "Create" ? true : null);
        }

        public bool Create(User user)
            => false;
        public ValueTask<AuthorizationResponse> ViewAsync(User user, Document document)
            => ValueTask.FromResult(AuthorizationResponse.Allow());
    }

    private sealed class SharedPolicy : Policy<IPrincipalIdentity, Document>
    {
        public bool Create(IPrincipalIdentity principal)
            => principal is ServiceAccount;

        public bool? BeforeAsync(IPrincipalIdentity principal, string ability, Document document)
            => principal is ServiceAccount ? document.OwnerId == 1 : null;

        public bool View(IPrincipalIdentity principal, Document document)
            => principal is User user && user.Id == document.OwnerId;
    }

    private enum CustomAbility
    {
        Publish
    }

    private record Document(long OwnerId);

    private record RestrictedDocument(long OwnerId) : Document(OwnerId);

    private sealed record DocumentProxy(long OwnerId) : RestrictedDocument(OwnerId);

    private sealed class RestrictedPolicy
    {
        public AuthorizationResponse View(User user, RestrictedDocument document)
            => AuthorizationResponse.DenyAsNotFound();
    }

    private sealed class Editor
    {
        public long UserId { get; set; }
    }

    private sealed class DocumentPolicy(Editor editor) : Policy<User, Document>
    {
        public bool Create(User user)
            => editor.UserId == user.Id;
        public Task<bool> PublishAsync(User user, Document document)
            => Task.FromResult(document.OwnerId == user.Id);
        public AuthorizationResponse View(User? user, Document document)
            => AuthorizationResponse.Allow();
    }

    private sealed class HiddenPolicy : Policy<User, Document>
    {
        public Task<AuthorizationResponse> ViewAsync(User user, Document document)
            => Task.FromResult(AuthorizationResponse.DenyAsNotFound("Hidden"));
    }
}
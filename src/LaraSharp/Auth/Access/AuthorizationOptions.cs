using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaraSharp.Auth.Access;

public sealed class AuthorizationOptions<TUser> : GateDefinitions<TUser> where TUser : Authenticatable
{
    private readonly Dictionary<Type, Type> _explicitPolicies = [];
    private readonly Dictionary<Type, Type> _discoveredPolicies = [];
    private readonly Dictionary<string, Type> _classGates = new(StringComparer.Ordinal);

    public AuthorizationOptions() : base(new(), guests: false)
        => IncludingGuests = new(Callbacks, guests: true);

    /// <summary>Register callbacks that also accept a null user on guest requests.</summary>
    public GateDefinitions<TUser?> IncludingGuests { get; }

    public void AddPolicy<TModel, TPolicy>() where TPolicy : class
    {
        _explicitPolicies.Add(typeof(TModel), typeof(TPolicy));
        _discoveredPolicies.Remove(typeof(TModel));
    }

    internal void AddDiscoveredPolicy(Type model, Type policy)
    {
        if (_explicitPolicies.ContainsKey(model))
        {
            return;
        }

        if (!_discoveredPolicies.TryAdd(model, policy) && _discoveredPolicies[model] != policy)
        {
            throw new InvalidOperationException($"Multiple policies for {model}. Register one explicitly with AddPolicy.");
        }
    }

    /// <summary>Resolve the gate in the current scope and call its public CheckAsync method with the user.</summary>
    public void AddGate<TGate>(AbilityName ability) where TGate : class
        => _classGates.Add(ability.Value, typeof(TGate));

    internal GateSettings<TUser?> Register(IServiceCollection services)
    {
        var policies = RegisterPolicies(services);
        var settings = Callbacks.Snapshot();

        foreach (var (ability, gate) in _classGates)
        {
            settings.Gates.Add(ability, AuthorizationMethod.ClassGate<TUser>(gate));
            services.TryAddScoped(gate);
        }

        services.TryAddScoped<IPolicyResolver<TUser>>(provider => new PolicyResolver<TUser>(provider, policies));
        services.TryAddScoped<IPolicyResolver<ServiceAccount>>(provider => new PolicyResolver<ServiceAccount>(provider, policies));
        services.TryAddScoped<IGate<TUser>>(provider => new Gate<TUser>(provider, settings,
            () => provider.GetRequiredService<Auth<TUser>>().IdentityAsync()));
        services.TryAddScoped<IGate>(provider => provider.GetRequiredService<IGate<TUser>>());

        return settings;
    }

    private Dictionary<Type, PolicyActions> RegisterPolicies(IServiceCollection services)
    {
        var policies = new Dictionary<Type, PolicyActions>();

        foreach (var (model, policy) in _explicitPolicies.Concat(_discoveredPolicies))
        {
            policies.Add(model, new PolicyActions(typeof(TUser), model, policy));
            services.TryAddScoped(policy);
        }

        return policies;
    }
}

public class GateDefinitions<TUser> where TUser : Authenticatable?
{
    internal GateSettings<TUser?> Callbacks { get; }
    private readonly bool _guests;

    internal GateDefinitions(GateSettings<TUser?> callbacks, bool guests)
    {
        Callbacks = callbacks;
        _guests = guests;
    }

    public void AddGate(AbilityName ability, Func<TUser, bool> check)
        => Define(ability, user => Task.FromResult<AuthorizationResponse>(check(user)));

    public void AddGate(AbilityName ability, Func<TUser, AuthorizationResponse> check)
        => Define(ability, user => Task.FromResult(check(user)));

    public void AddGate(AbilityName ability, Func<TUser, Task<bool>> check)
        => Define(ability, async user => await check(user));

    public void AddGate(AbilityName ability, Func<TUser, Task<AuthorizationResponse>> check)
        => Define(ability, check);

    [OverloadResolutionPriority(-1)]
    public void AddGate(AbilityName ability, Func<TUser, ValueTask<bool>> check)
        => Define(ability, async user => await check(user));

    [OverloadResolutionPriority(-1)]
    public void AddGate(AbilityName ability, Func<TUser, ValueTask<AuthorizationResponse>> check)
        => Define(ability, user => check(user).AsTask());

    private bool Accepts(TUser? user)
        => _guests || user is not null;

    private void Define(AbilityName ability, Func<TUser, Task<AuthorizationResponse>> check)
        => Callbacks.Gates.Add(ability.Value, (_, user) => Accepts(user)
            ? check(user!)
            : Task.FromResult(AuthorizationResponse.Deny()));

    /// <summary>Return null to continue checking the ability.</summary>
    public void Before(Func<TUser, string, object?, bool?> hook)
        => Before((user, ability, resource) => ValueTask.FromResult(hook(user, ability, resource)));

    [OverloadResolutionPriority(-1)]
    public void Before(Func<TUser, string, object?, Task<bool?>> hook)
        => Before((user, ability, resource) => new ValueTask<bool?>(hook(user, ability, resource)));

    [OverloadResolutionPriority(-2)]
    public void Before(Func<TUser, string, object?, ValueTask<bool?>> hook)
        => Callbacks.Before.Add((user, ability, resource) => Accepts(user)
            ? hook(user!, ability, resource)
            : default);

    /// <summary>Only a missing decision can be filled. Observers receive the final response.</summary>
    public void After(Func<TUser, string, object?, AuthorizationResponse?, bool?> hook)
        => Callbacks.After.Add((user, ability, resource, response) => Accepts(user)
            ? hook(user!, ability, resource, response)
            : null);

    public void Evaluated(Action<TUser, string, object?, AuthorizationResponse> observer)
        => Callbacks.Observers.Add((user, ability, resource, response) =>
        {
            if (Accepts(user))
            {
                observer(user!, ability, resource, response);
            }
        });
}

internal delegate Task<AuthorizationResponse> GateCheck<TUser>(IServiceProvider services, TUser user);

internal delegate ValueTask<bool?> BeforeGate<TUser>(TUser user, string ability, object? resource);

internal delegate bool? AfterGate<TUser>(TUser user, string ability, object? resource, AuthorizationResponse? response);

internal delegate void GateObserver<TUser>(TUser user, string ability, object? resource, AuthorizationResponse response);

internal sealed record GateSettings<TUser>(
    Dictionary<string, GateCheck<TUser>> Gates,
    List<BeforeGate<TUser>> Before,
    List<AfterGate<TUser>> After,
    List<GateObserver<TUser>> Observers)
{
    internal GateSettings() : this(new(StringComparer.Ordinal), [], [], [])
    {
    }

    internal GateSettings<TUser> Snapshot()
        => new(new(Gates, StringComparer.Ordinal), [.. Before], [.. After], [.. Observers]);
}
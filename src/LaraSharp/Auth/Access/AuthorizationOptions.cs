using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaraSharp.Auth.Access;

public sealed class AuthorizationOptions<TUser> : GateDefinitions<TUser> where TUser : Authenticatable
{
    private readonly Dictionary<Type, Type> _policies = [];
    private readonly Dictionary<Type, Type> _discovered = [];
    private readonly Dictionary<string, Type> _classGates = new(StringComparer.Ordinal);

    public AuthorizationOptions() : base(new(), guests: false)
        => IncludingGuests = new(Callbacks, guests: true);

    /// <summary>Register callbacks that also accept a null user on guest requests.</summary>
    public GateDefinitions<TUser?> IncludingGuests { get; }

    public void AddPolicy<TModel, TPolicy>() where TPolicy : class
    {
        _policies.Add(typeof(TModel), typeof(TPolicy));
        _discovered.Remove(typeof(TModel));
    }

    internal void AddDiscoveredPolicy(Type model, Type policy)
    {
        if (_policies.ContainsKey(model))
        {
            return;
        }

        if (!_discovered.TryAdd(model, policy) && _discovered[model] != policy)
        {
            throw new InvalidOperationException($"Multiple policies for {model}. Register one explicitly with AddPolicy.");
        }
    }

    /// <summary>Resolve the gate in the current scope and call its public CheckAsync method with the user.</summary>
    public void AddGate<TGate>(AbilityName ability) where TGate : class
        => _classGates.Add(ability.Value, typeof(TGate));

    internal void Register(IServiceCollection services)
    {
        var policies = RegisterPolicies(services);
        var settings = RegisterGates(services);

        services.TryAddScoped<IPolicyResolver<TUser>>(provider => new PolicyResolver<TUser>(provider, policies));
        services.TryAddScoped<IPolicyResolver<ServiceAccount>>(provider => new PolicyResolver<ServiceAccount>(provider, policies));
        services.TryAddScoped<IGate<TUser>>(provider => new Gate<TUser>(provider, settings,
            () => provider.GetRequiredService<Auth<TUser>>().IdentityAsync()));
        services.TryAddScoped<IGate>(provider => provider.GetRequiredService<IGate<TUser>>());
    }

    private Dictionary<Type, PolicyActions> RegisterPolicies(IServiceCollection services)
    {
        var policies = new Dictionary<Type, PolicyActions>();
        foreach (var (model, policy) in _policies.Concat(_discovered))
        {
            policies.Add(model, new PolicyActions(typeof(TUser), model, policy));
            services.TryAddScoped(policy);
        }

        return policies;
    }

    private GateSettings<TUser?> RegisterGates(IServiceCollection services)
    {
        var gates = new Dictionary<string, GateCheck<TUser?>>(Callbacks.Gates, StringComparer.Ordinal);
        foreach (var (ability, gate) in _classGates)
        {
            gates.Add(ability, AuthorizationMethod.ClassGate<TUser>(gate));
            services.TryAddScoped(gate);
        }

        return new GateSettings<TUser?>(gates, [.. Callbacks.Before], [.. Callbacks.After], [.. Callbacks.Observers]);
    }
}

public class GateDefinitions<TUser> where TUser : Authenticatable?
{
    internal GateCallbacks<TUser?> Callbacks { get; }
    private readonly bool _guests;

    internal GateDefinitions(GateCallbacks<TUser?> callbacks, bool guests)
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

    private void Define(AbilityName ability, Func<TUser, Task<AuthorizationResponse>> check)
        => Callbacks.Gates.Add(ability.Value, (_, user) => user is not null || _guests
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
        => Callbacks.Before.Add((user, ability, resource) => user is not null || _guests
            ? hook(user!, ability, resource)
            : default);

    /// <summary>Only a missing decision can be filled. Observers receive the final response.</summary>
    public void After(Func<TUser, string, object?, AuthorizationResponse?, bool?> hook)
        => Callbacks.After.Add((user, ability, resource, response) => user is not null || _guests
            ? hook(user!, ability, resource, response)
            : null);

    public void Evaluated(Action<TUser, string, object?, AuthorizationResponse> observer)
        => Callbacks.Observers.Add((user, ability, resource, response) =>
        {
            if (user is not null || _guests)
            {
                observer(user!, ability, resource, response);
            }
        });
}

internal sealed class GateCallbacks<TUser>
{
    internal Dictionary<string, GateCheck<TUser>> Gates { get; } = new(StringComparer.Ordinal);
    internal List<BeforeGate<TUser>> Before { get; } = [];
    internal List<AfterGate<TUser>> After { get; } = [];
    internal List<GateObserver<TUser>> Observers { get; } = [];
}

internal delegate Task<AuthorizationResponse> GateCheck<TUser>(IServiceProvider services, TUser? user);
internal delegate ValueTask<bool?> BeforeGate<TUser>(TUser? user, string ability, object? resource);
internal delegate bool? AfterGate<TUser>(TUser? user, string ability, object? resource, AuthorizationResponse? response);
internal delegate void GateObserver<TUser>(TUser? user, string ability, object? resource, AuthorizationResponse response);

internal sealed record GateSettings<TUser>(
    IReadOnlyDictionary<string, GateCheck<TUser>> Gates,
    BeforeGate<TUser>[] Before,
    AfterGate<TUser>[] After,
    GateObserver<TUser>[] Observers);

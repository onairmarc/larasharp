using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaraSharp.Auth.Access;

public sealed class AuthorizationOptions
{
    private readonly Dictionary<Type, Type> _policies = [];
    private readonly Dictionary<Type, Type> _discovered = [];
    private readonly Dictionary<string, GateCheck> _gates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Type> _classGates = new(StringComparer.Ordinal);
    private readonly List<BeforeGate> _before = [];
    private readonly List<AfterGate> _after = [];
    private readonly List<GateObserver> _observers = [];

    public void AddPolicy<TModel, TPolicy>() where TPolicy : class
        => _policies.Add(typeof(TModel), typeof(TPolicy));

    internal void AddDiscoveredPolicy(Type model, Type policy)
    {
        if (!_policies.ContainsKey(model) && !_discovered.TryAdd(model, policy) && _discovered[model] != policy)
        {
            throw new InvalidOperationException($"Multiple policies for {model}. Register one explicitly with AddPolicy.");
        }
    }

    /// <summary>Resolve the gate in the current scope and call its public CheckAsync method with the user.</summary>
    public void AddGate<TGate>(AbilityName ability) where TGate : class
        => _classGates.Add(ability.Value, typeof(TGate));

    public void AddGate<TUser>(AbilityName ability, Func<TUser, bool> check) where TUser : Authenticatable?
        => AddGate<TUser>(ability, check, user => Task.FromResult<AuthorizationResponse>(check(user)));

    public void AddGate<TUser>(AbilityName ability, Func<TUser, AuthorizationResponse> check) where TUser : Authenticatable?
        => AddGate<TUser>(ability, check, user => Task.FromResult(check(user)));

    public void AddGate<TUser>(AbilityName ability, Func<TUser, Task<bool>> check) where TUser : Authenticatable?
        => AddGate<TUser>(ability, check, async user => await check(user));

    public void AddGate<TUser>(AbilityName ability, Func<TUser, Task<AuthorizationResponse>> check) where TUser : Authenticatable?
        => AddGate<TUser>(ability, check, check);

    [OverloadResolutionPriority(-1)]
    public void AddGate<TUser>(AbilityName ability, Func<TUser, ValueTask<bool>> check) where TUser : Authenticatable?
        => AddGate<TUser>(ability, check, async user => await check(user));

    [OverloadResolutionPriority(-1)]
    public void AddGate<TUser>(AbilityName ability, Func<TUser, ValueTask<AuthorizationResponse>> check) where TUser : Authenticatable?
        => AddGate<TUser>(ability, check, user => check(user).AsTask());

    private void AddGate<TUser>(AbilityName ability, Delegate handler, Func<TUser, Task<AuthorizationResponse>> check)
        where TUser : Authenticatable?
    {
        var accepts = AcceptsUser<TUser>(handler);
        _gates.Add(ability.Value, (_, user) => accepts(user)
            ? check((TUser)user!)
            : Task.FromResult(AuthorizationResponse.Deny()));
    }

    /// <summary>Return null to continue checking the ability.</summary>
    public void Before<TUser>(Func<TUser, string, object?, bool?> hook) where TUser : Authenticatable?
        => Before<TUser>(hook, (user, ability, resource) => ValueTask.FromResult(hook(user, ability, resource)));

    [OverloadResolutionPriority(-1)]
    public void Before<TUser>(Func<TUser, string, object?, Task<bool?>> hook) where TUser : Authenticatable?
        => Before<TUser>(hook, (user, ability, resource) => new ValueTask<bool?>(hook(user, ability, resource)));

    [OverloadResolutionPriority(-2)]
    public void Before<TUser>(Func<TUser, string, object?, ValueTask<bool?>> hook) where TUser : Authenticatable?
        => Before<TUser>(hook, hook);

    private void Before<TUser>(Delegate handler, Func<TUser, string, object?, ValueTask<bool?>> hook) where TUser : Authenticatable?
    {
        var accepts = AcceptsUser<TUser>(handler);
        _before.Add((user, ability, resource) => accepts(user)
            ? hook((TUser)user!, ability, resource)
            : default);
    }

    /// <summary>Only a missing decision can be filled. Observers receive the final response.</summary>
    public void After<TUser>(Func<TUser, string, object?, AuthorizationResponse?, bool?> hook) where TUser : Authenticatable?
    {
        var accepts = AcceptsUser<TUser>(hook);
        _after.Add((user, ability, resource, response) => accepts(user)
            ? hook((TUser)user!, ability, resource, response)
            : null);
    }

    public void Evaluated<TUser>(Action<TUser, string, object?, AuthorizationResponse> observer) where TUser : Authenticatable?
    {
        var accepts = AcceptsUser<TUser>(observer);
        _observers.Add((user, ability, resource, response) =>
        {
            if (accepts(user))
            {
                observer((TUser)user!, ability, resource, response);
            }
        });
    }

    private static Predicate<Authenticatable?> AcceptsUser<TUser>(Delegate handler) where TUser : Authenticatable?
    {
        var parameter = handler.Method.GetParameters()[0];
        var guests = new NullabilityInfoContext().Create(parameter).ReadState == NullabilityState.Nullable;
        return user => user is null ? guests : user is TUser;
    }

    internal void Register<TUser>(IServiceCollection services) where TUser : Authenticatable
    {
        var policies = new Dictionary<Type, PolicyActions>();
        foreach (var (model, policy) in _policies.Concat(_discovered.Where(pair => !_policies.ContainsKey(pair.Key))))
        {
            policies.Add(model, new PolicyActions(typeof(TUser), model, policy));
            services.TryAddScoped(policy);
        }

        var gates = new Dictionary<string, GateCheck>(_gates, StringComparer.Ordinal);
        foreach (var (ability, gate) in _classGates)
        {
            gates.Add(ability, AuthorizationMethod.ClassGate(gate, typeof(TUser)));
            services.TryAddScoped(gate);
        }

        var settings = new GateSettings(gates, [.. _before], [.. _after], [.. _observers]);
        services.TryAddScoped<IPolicyResolver<TUser>>(provider => new PolicyResolver<TUser>(provider, policies));
        services.TryAddScoped<IGate<TUser>>(provider => new Gate<TUser>(provider, settings,
            () => provider.GetRequiredService<Auth<TUser>>().UserAsync()));
    }
}

internal delegate Task<AuthorizationResponse> GateCheck(IServiceProvider services, Authenticatable? user);
internal delegate ValueTask<bool?> BeforeGate(Authenticatable? user, string ability, object? resource);
internal delegate bool? AfterGate(Authenticatable? user, string ability, object? resource, AuthorizationResponse? response);
internal delegate void GateObserver(Authenticatable? user, string ability, object? resource, AuthorizationResponse response);

internal sealed record GateSettings(
    IReadOnlyDictionary<string, GateCheck> Gates,
    BeforeGate[] Before,
    AfterGate[] After,
    GateObserver[] Observers);

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth.Access;

internal sealed class PolicyActions
{
    private readonly Type _policy;
    private readonly AuthorizationMethod? _before;
    private readonly Dictionary<string, AuthorizationMethod> _classActions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AuthorizationMethod> _instanceActions = new(StringComparer.OrdinalIgnoreCase);

    internal PolicyActions(Type user, Type model, Type policy)
    {
        _policy = policy;
        var principal = ResolvePrincipalType(policy, user, model);

        foreach (var method in policy.GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            var parameters = method.GetParameters();
            var acceptsPrincipal = !method.ContainsGenericParameters
                                   && parameters is [var account, ..] && account.ParameterType == principal;

            if (method.Name == "BeforeAsync")
            {
                if (_before is not null || !acceptsPrincipal || !MatchesBefore(parameters, model))
                {
                    throw new InvalidOperationException($"Expected one {policy}.BeforeAsync accepting the principal, optional ability name, and optional model.");
                }

                _before = new AuthorizationMethod(method, parameters, before: true);
            }
            else if (acceptsPrincipal && !method.IsSpecialName && method.DeclaringType != typeof(object))
            {
                RegisterAction(method, parameters, model);
            }
        }
    }

    private void RegisterAction(MethodInfo method, ParameterInfo[] parameters, Type model)
    {
        var actions = parameters switch
        {
            [_] => _classActions,
            [_, var resource] when resource.ParameterType == model => _instanceActions,
            _ => null
        };

        if (actions is null)
        {
            return;
        }

        const string suffix = "Async";
        var ability = method.Name.EndsWith(suffix, StringComparison.Ordinal) ? method.Name[..^suffix.Length] : method.Name;

        if (!actions.TryAdd(ability, new AuthorizationMethod(method, parameters)))
        {
            throw new InvalidOperationException($"Ambiguous policy action {_policy}.{ability}.");
        }
    }

    private static Type ResolvePrincipalType(Type policy, Type user, Type model)
    {
        for (var current = policy.BaseType; current is not null; current = current.BaseType)
        {
            if (!current.IsGenericType || current.GetGenericTypeDefinition() != typeof(Policy<,>))
            {
                continue;
            }

            var arguments = current.GetGenericArguments();
            var declaredModel = arguments[1];
            if (declaredModel != model)
            {
                throw new InvalidOperationException($"Policy {policy} declares model {declaredModel} but was registered for {model}.");
            }

            return arguments[0];
        }

        return user;
    }

    private static bool MatchesBefore(ParameterInfo[] parameters, Type model)
        => parameters switch
        {
            [_] => true,
            [_, var ability] => ability.ParameterType == typeof(string),
            [_, var ability, var resource] => ability.ParameterType == typeof(string) && resource.ParameterType == model,
            _ => false
        };

    internal async Task<AuthorizationResponse?> InspectAsync(IServiceProvider services, IPrincipalIdentity? principal, string ability, object resource)
    {
        var actions = resource is Type ? _classActions : _instanceActions;

        if (!actions.TryGetValue(ability, out var action))
        {
            return null;
        }

        if (!action.Accepts(principal))
        {
            return AuthorizationResponse.Deny();
        }

        var policy = services.GetRequiredService(_policy);

        if (_before is not null && await _before.BeforeAsync(policy, principal, ability, resource) is { } decision)
        {
            return decision;
        }

        return await action.CheckAsync(policy, principal, resource);
    }
}

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth.Access;

internal sealed class PolicyActions
{
    private readonly Type _policy;
    private readonly Type _principal;
    private readonly AuthorizationMethod? _before;
    private readonly Dictionary<string, AuthorizationMethod> _classActions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AuthorizationMethod> _instanceActions = new(StringComparer.OrdinalIgnoreCase);

    internal PolicyActions(Type user, Type model, Type policy)
    {
        _policy = policy;
        _principal = user;
        for (var current = policy.BaseType; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(Policy<,>))
            {
                _principal = current.GetGenericArguments()[0];
                break;
            }
        }

        foreach (var method in policy.GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            var parameters = method.GetParameters();
            var acceptsPrincipal = !method.ContainsGenericParameters && parameters is [var account, ..] && account.ParameterType == _principal;

            if (method.Name == "BeforeAsync")
            {
                var validParameters = parameters switch
                {
                    [_] => true,
                    [_, var ability] => ability.ParameterType == typeof(string),
                    [_, var ability, var resource] => ability.ParameterType == typeof(string) && resource.ParameterType == model,
                    _ => false
                };
                if (_before is not null || !acceptsPrincipal || !validParameters)
                {
                    throw new InvalidOperationException($"Expected one {policy}.BeforeAsync accepting the principal, optional ability name, and optional model.");
                }

                _before = new AuthorizationMethod(method, before: true);
                continue;
            }

            if (method.IsSpecialName || !acceptsPrincipal || method.DeclaringType == typeof(object))
            {
                continue;
            }

            var actions = parameters switch
            {
                [_] => _classActions,
                [_, var resource] when resource.ParameterType == model => _instanceActions,
                _ => null
            };
            if (actions is null)
            {
                continue;
            }

            var name = method.Name.EndsWith("Async", StringComparison.Ordinal) ? method.Name[..^5] : method.Name;
            if (!actions.TryAdd(name, new AuthorizationMethod(method)))
            {
                throw new InvalidOperationException($"Ambiguous policy action {policy}.{name}.");
            }
        }
    }

    internal async Task<AuthorizationResponse?> InspectAsync(IServiceProvider services, IPrincipalIdentity? principal, string ability, object resource)
    {
        var actions = resource is Type ? _classActions : _instanceActions;
        if (!actions.TryGetValue(ability, out var action))
        {
            return null;
        }

        if (principal is null ? !action.Guests : !_principal.IsInstanceOfType(principal))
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

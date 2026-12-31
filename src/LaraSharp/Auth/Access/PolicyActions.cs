using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth.Access;

internal sealed class PolicyActions
{
    private readonly Type _policy;
    private readonly AuthorizationMethod? _before;
    private readonly bool _beforeRequiresModel;
    private readonly Dictionary<string, AuthorizationMethod> _classActions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AuthorizationMethod> _instanceActions = new(StringComparer.OrdinalIgnoreCase);

    internal PolicyActions(Type user, Type model, Type policy)
    {
        _policy = policy;
        foreach (var method in policy.GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            var parameters = method.GetParameters();
            if (method.Name == "BeforeAsync")
            {
                if (_before is not null || method.ContainsGenericParameters || parameters.Length is < 1 or > 3
                    || parameters[0].ParameterType != user || (parameters.Length >= 2 && parameters[1].ParameterType != typeof(string))
                    || (parameters.Length == 3 && parameters[2].ParameterType != model))
                {
                    throw new InvalidOperationException($"Expected one {policy}.BeforeAsync accepting the user, optional ability name, and optional model.");
                }

                _before = new AuthorizationMethod(method, before: true);
                _beforeRequiresModel = parameters.Length == 3;
                continue;
            }

            if (method.IsSpecialName || method.ContainsGenericParameters || method.DeclaringType == typeof(object)
                || parameters.Length is not (1 or 2) || parameters[0].ParameterType != user
                || (parameters.Length == 2 && parameters[1].ParameterType != model))
            {
                continue;
            }

            var name = method.Name.EndsWith("Async", StringComparison.Ordinal) ? method.Name[..^5] : method.Name;
            var actions = parameters.Length == 1 ? _classActions : _instanceActions;
            if (!actions.TryAdd(name, new AuthorizationMethod(method)))
            {
                throw new InvalidOperationException($"Ambiguous policy action {policy}.{name}.");
            }
        }
    }

    internal async Task<AuthorizationResponse?> InspectAsync(IServiceProvider services, Authenticatable? user, string ability, object resource)
    {
        var actions = resource is Type ? _classActions : _instanceActions;
        if (!actions.TryGetValue(ability, out var action))
        {
            return null;
        }

        if (user is null && !action.Guests)
        {
            return AuthorizationResponse.Deny();
        }

        var policy = services.GetRequiredService(_policy);
        if (_before is not null && (user is not null || _before.Guests) && (!_beforeRequiresModel || resource is not Type))
        {
            var decision = await _before.DecideAsync(policy, user, ability, resource);
            if (decision is not null)
            {
                return decision;
            }
        }

        return await action.CheckAsync(policy, user, resource);
    }
}

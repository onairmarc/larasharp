using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth.Access;

internal sealed class AuthorizationMethod
{
    private delegate TResult Invoke<TResult>(object target, IPrincipalIdentity? principal, string? ability, object? resource);

    private readonly Invoke<ValueTask<AuthorizationResponse?>> _invoke;
    private readonly Type _principal;
    private readonly bool _guests;
    private readonly bool _requiresModel;

    internal AuthorizationMethod(MethodInfo method, ParameterInfo[] parameters, bool before = false)
    {
        _principal = parameters[0].ParameterType;
        _guests = new NullabilityInfoContext().Create(parameters[0]).ReadState == NullabilityState.Nullable;
        var target = Expression.Parameter(typeof(object), "target");
        var principal = Expression.Parameter(typeof(IPrincipalIdentity), "principal");
        var ability = Expression.Parameter(typeof(string), "ability");
        var resource = Expression.Parameter(typeof(object), "resource");
        ParameterExpression[] inputs = before ? [principal, ability, resource] : [principal, resource];
        _requiresModel = parameters.Length == inputs.Length;
        var arguments = parameters.Select((parameter, index) => Expression.Convert(inputs[index], parameter.ParameterType));
        var call = Expression.Call(Expression.Convert(target, method.DeclaringType!), method, arguments);
        _invoke = Bind<bool>(allowed => allowed)
                  ?? Bind<AuthorizationResponse?>(response => response)
                  ?? (before ? Bind<bool?>(OptionalDecision) : null)
                  ?? throw new InvalidOperationException($"Unsupported authorization result for {method.DeclaringType}.{method.Name}.");

        static AuthorizationResponse? OptionalDecision(bool? allowed)
            => allowed is { } decision ? (AuthorizationResponse)decision : null;

        Invoke<TResult> Compile<TResult>()
            => Expression.Lambda<Invoke<TResult>>(call, target, principal, ability, resource).Compile();

        Invoke<ValueTask<AuthorizationResponse?>>? Bind<T>(Func<T, AuthorizationResponse?> convert)
        {
            if (method.ReturnType == typeof(T))
            {
                var invoke = Compile<T>();

                return (instance, account, name, model) => ValueTask.FromResult(convert(invoke(instance, account, name, model)));
            }

            if (method.ReturnType == typeof(Task<T>))
            {
                var invoke = Compile<Task<T>?>();

                return async (instance, account, name, model) =>
                {
                    var task = invoke(instance, account, name, model)
                               ?? throw new InvalidOperationException($"{method.DeclaringType}.{method.Name} returned a null task.");

                    return convert(await task);
                };
            }

            if (method.ReturnType == typeof(ValueTask<T>))
            {
                var invoke = Compile<ValueTask<T>>();

                return async (instance, account, name, model) => convert(await invoke(instance, account, name, model));
            }

            return null;
        }
    }

    internal static GateCheck<TUser?> ClassGate<TUser>(Type gate) where TUser : Authenticatable
    {
        var user = typeof(TUser);
        var method = gate.GetMethod("CheckAsync", BindingFlags.Public | BindingFlags.Instance | BindingFlags.ExactBinding, [user]);

        if (method is null || method.ContainsGenericParameters)
        {
            throw new InvalidOperationException($"{gate} requires a public CheckAsync({user.Name}) method.");
        }

        var check = new AuthorizationMethod(method, method.GetParameters());

        return (services, account) => check.Accepts(account)
            ? check.CheckAsync(services.GetRequiredService(gate), account, null)
            : Task.FromResult(AuthorizationResponse.Deny());
    }

    internal bool Accepts(IPrincipalIdentity? principal)
        => principal is null ? _guests : _principal.IsInstanceOfType(principal);

    internal async Task<AuthorizationResponse> CheckAsync(object target, IPrincipalIdentity? principal, object? resource)
        => await _invoke(target, principal, null, resource)
           ?? throw new InvalidOperationException($"{target.GetType()} returned no authorization result.");

    internal ValueTask<AuthorizationResponse?> BeforeAsync(object target, IPrincipalIdentity? principal, string ability, object resource)
        => !Accepts(principal) || (resource is Type && _requiresModel)
            ? default
            : _invoke(target, principal, ability, resource);
}
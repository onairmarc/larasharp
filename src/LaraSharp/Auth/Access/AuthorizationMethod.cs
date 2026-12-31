using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth.Access;

internal sealed class AuthorizationMethod
{
    private delegate TResult Invoke<TResult>(object target, Authenticatable? user, object? argument, object? resource);

    private readonly Invoke<ValueTask<AuthorizationResponse?>> _invoke;
    internal bool Guests { get; }

    internal AuthorizationMethod(MethodInfo method, bool before = false)
    {
        var parameters = method.GetParameters();
        Guests = new NullabilityInfoContext().Create(parameters[0]).ReadState == NullabilityState.Nullable;
        var target = Expression.Parameter(typeof(object));
        ParameterExpression[] inputs =
        [
            Expression.Parameter(typeof(Authenticatable), "user"),
            Expression.Parameter(typeof(object), "argument"),
            Expression.Parameter(typeof(object), "resource")
        ];
        var arguments = parameters.Select((parameter, index) => Expression.Convert(inputs[index], parameter.ParameterType));
        var call = Expression.Call(Expression.Convert(target, method.DeclaringType!), method, arguments);
        _invoke = Bind<bool>(allowed => allowed)
            ?? Bind<AuthorizationResponse?>(response => response)
            ?? (before ? Bind<bool?>(OptionalDecision) : null)
            ?? throw new InvalidOperationException($"Unsupported authorization result for {method.DeclaringType}.{method.Name}.");

        static AuthorizationResponse? OptionalDecision(bool? allowed)
            => allowed is { } decision ? (AuthorizationResponse)decision : null;

        Invoke<TResult> Compile<TResult>()
            => Expression.Lambda<Invoke<TResult>>(call, [target, .. inputs]).Compile();

        Invoke<ValueTask<AuthorizationResponse?>>? Bind<T>(Func<T, AuthorizationResponse?> convert)
        {
            if (method.ReturnType == typeof(T))
            {
                var invoke = Compile<T>();
                return (instance, account, arg, model) => ValueTask.FromResult(convert(invoke(instance, account, arg, model)));
            }

            if (method.ReturnType == typeof(Task<T>))
            {
                var invoke = Compile<Task<T>?>();
                return async (instance, account, arg, model) =>
                {
                    var task = invoke(instance, account, arg, model);
                    return task is null ? null : convert(await task);
                };
            }

            if (method.ReturnType == typeof(ValueTask<T>))
            {
                var invoke = Compile<ValueTask<T>>();
                return async (instance, account, arg, model) => convert(await invoke(instance, account, arg, model));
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

        var check = new AuthorizationMethod(method);
        return (services, account) => account is null && !check.Guests
            ? Task.FromResult(AuthorizationResponse.Deny())
            : check.CheckAsync(services.GetRequiredService(gate), account, null);
    }

    internal async Task<AuthorizationResponse> CheckAsync(object target, Authenticatable? user, object? resource)
        => await DecideAsync(target, user, resource)
            ?? throw new InvalidOperationException($"{target.GetType()} returned no authorization result.");

    internal ValueTask<AuthorizationResponse?> DecideAsync(object target, Authenticatable? user, object? argument, object? resource = null)
        => _invoke(target, user, argument, resource);
}

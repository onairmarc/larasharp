namespace LaraSharp.Auth.Access;

/// <summary>
/// Define public instance methods named for each ability, optionally ending in Async.
/// Take the principal alone for class actions or the principal and model for instance actions.
/// Use IPrincipalIdentity to accept both users and service accounts. Only nullable parameters admit guests.
/// An optional public BeforeAsync(TPrincipal principal, string ability) runs only for a matching action.
/// Add a third TModel parameter to run it only for instance actions.
/// Return null to defer to the action, or a decision to skip it.
/// </summary>
public abstract class Policy<TPrincipal, TModel> where TPrincipal : class, IPrincipalIdentity;

public interface IPolicyResolver<TUser> where TUser : class, IPrincipalIdentity
{
    /// <summary>Return null when no policy action matches the model and ability.</summary>
    Task<AuthorizationResponse?> ResolveAsync(TUser? user, AbilityName ability, object resource);
}

internal sealed class PolicyResolver<TPrincipal>(IServiceProvider services, Dictionary<Type, PolicyActions> policies)
    : IPolicyResolver<TPrincipal> where TPrincipal : class, IPrincipalIdentity
{
    public Task<AuthorizationResponse?> ResolveAsync(TPrincipal? user, AbilityName ability, object resource)
    {
        for (var model = resource as Type ?? resource.GetType(); model is not null; model = model.BaseType)
        {
            if (policies.TryGetValue(model, out var actions))
            {
                return actions.InspectAsync(services, user, ability.Value, resource);
            }
        }

        return Task.FromResult<AuthorizationResponse?>(null);
    }
}

[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class GeneratedPolicyAttribute(Type modelType, Type policyType) : Attribute
{
    public Type ModelType { get; } = modelType;
    public Type PolicyType { get; } = policyType;
}

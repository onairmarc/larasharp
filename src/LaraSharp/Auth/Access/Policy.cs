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

[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class GeneratedPolicyAttribute(Type modelType, Type policyType) : Attribute
{
    public Type ModelType { get; } = modelType;
    public Type PolicyType { get; } = policyType;
}

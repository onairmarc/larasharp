namespace LaraSharp.Auth.Access;

/// <summary>
/// Define public instance methods named for each ability, optionally ending in Async.
/// Take the user alone for class actions or the user and model for instance actions.
/// Only nullable user parameters admit guests.
/// An optional public BeforeAsync(TUser user, string ability) runs only for a matching action.
/// Add a third TModel parameter to run it only for instance actions.
/// Return null to defer to the action, or a decision to skip it.
/// </summary>
public abstract class Policy<TUser, TModel> where TUser : Authenticatable;

[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class GeneratedPolicyAttribute(Type modelType, Type policyType) : Attribute
{
    public Type ModelType { get; } = modelType;
    public Type PolicyType { get; } = policyType;
}

namespace LaraSharp.Auth.Access;

public interface IPolicyResolver<TUser> where TUser : class, IPrincipalIdentity
{
    /// <summary>Return null when no policy action matches the model and ability.</summary>
    Task<AuthorizationResponse?> ResolveAsync(TUser? user, AbilityName ability, object resource);
}

internal sealed class PolicyResolver<TUser>(IServiceProvider services, Dictionary<Type, PolicyActions> policies)
    : IPolicyResolver<TUser> where TUser : class, IPrincipalIdentity
{
    public Task<AuthorizationResponse?> ResolveAsync(TUser? user, AbilityName ability, object resource)
    {
        var model = resource as Type ?? resource.GetType();
        return policies.TryGetValue(model, out var actions)
            ? actions.InspectAsync(services, user, ability.Value, resource)
            : Task.FromResult<AuthorizationResponse?>(null);
    }
}

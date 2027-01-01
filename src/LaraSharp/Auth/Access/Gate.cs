using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth.Access;

public interface IGate<TUser> : IGate where TUser : Authenticatable
{
    IGate<TUser> ForUser(TUser? user);
}

public interface IGate
{
    Task<AuthorizationResponse> InspectAsync(AbilityName ability, object? resource = null);

    Task<AuthorizationResponse> InspectAsync<TModel>(AbilityName ability)
        => InspectAsync(ability, typeof(TModel));

    async Task<bool> AllowsAsync(AbilityName ability, object? resource = null)
        => (await InspectAsync(ability, resource)).Allowed;

    Task<bool> AllowsAsync<TModel>(AbilityName ability)
        => AllowsAsync(ability, typeof(TModel));

    async Task<bool> DeniesAsync(AbilityName ability, object? resource = null)
        => (await InspectAsync(ability, resource)).Denied;

    Task<bool> DeniesAsync<TModel>(AbilityName ability)
        => DeniesAsync(ability, typeof(TModel));

    async Task<AuthorizationResponse> AuthorizeAsync(AbilityName ability, object? resource = null)
        => (await InspectAsync(ability, resource)).Authorize();

    Task<AuthorizationResponse> AuthorizeAsync<TModel>(AbilityName ability)
        => AuthorizeAsync(ability, typeof(TModel));
}

internal sealed class Gate<TUser>(IServiceProvider services, GateSettings<TUser?> settings, Func<Task<IPrincipalIdentity?>> resolveIdentity)
    : IGate<TUser> where TUser : Authenticatable
{
    public IGate<TUser> ForUser(TUser? user)
        => new Gate<TUser>(services, settings, () => Task.FromResult<IPrincipalIdentity?>(user));

    public async Task<AuthorizationResponse> InspectAsync(AbilityName ability, object? resource = null)
    {
        ArgumentNullException.ThrowIfNull(ability);
        var identity = await resolveIdentity();

        if (identity is ServiceAccount account)
        {
            var result = resource is null ? null : await ResolvePolicyAsync(account, ability, resource);

            return result ?? AuthorizationResponse.Deny();
        }

        var user = (TUser?)identity;
        var response = await DecideAsync(user, ability, resource);

        foreach (var after in settings.After)
        {
            var decision = after(user, ability.Value, resource, response);

            if (response is null && decision is bool allowed)
            {
                response = allowed;
            }
        }

        response ??= AuthorizationResponse.Deny();

        foreach (var observer in settings.Observers)
        {
            observer(user, ability.Value, resource, response);
        }

        return response;
    }

    private async Task<AuthorizationResponse?> DecideAsync(TUser? user, AbilityName ability, object? resource)
    {
        foreach (var before in settings.Before)
        {
            if (await before(user, ability.Value, resource) is bool decision)
            {
                return decision;
            }
        }

        if (resource is not null)
        {
            return await ResolvePolicyAsync(user, ability, resource);
        }

        if (settings.Gates.TryGetValue(ability.Value, out var gate))
        {
            return await gate(services, user) ?? throw new InvalidOperationException($"Gate {ability} returned no authorization result.");
        }

        return null;
    }

    private Task<AuthorizationResponse?> ResolvePolicyAsync<TPrincipal>(TPrincipal? principal, AbilityName ability, object resource)
        where TPrincipal : class, IPrincipalIdentity
        => services.GetRequiredService<IPolicyResolver<TPrincipal>>().ResolveAsync(principal, ability, resource);
}
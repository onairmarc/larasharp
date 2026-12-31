using LaraSharp.Auth.RBAC;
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
    {
        var response = await InspectAsync(ability, resource);
        return response.Allowed ? response : throw new AuthorizationException(response);
    }

    Task<AuthorizationResponse> AuthorizeAsync<TModel>(AbilityName ability)
        => AuthorizeAsync(ability, typeof(TModel));
}

internal sealed class Gate<TUser>(IServiceProvider services, GateSettings<TUser?> settings, Func<Task<TUser?>> resolveUser)
    : IGate<TUser> where TUser : Authenticatable
{
    public IGate<TUser> ForUser(TUser? user)
        => new Gate<TUser>(services, settings, () => Task.FromResult(user));

    public async Task<AuthorizationResponse> InspectAsync(AbilityName ability, object? resource = null)
    {
        ArgumentNullException.ThrowIfNull(ability);
        var user = await resolveUser();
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
            return await services.GetRequiredService<IPolicyResolver<TUser>>().ResolveAsync(user, ability, resource);
        }

        if (settings.Gates.TryGetValue(ability.Value, out var gate))
        {
            return await gate(services, user) ?? throw new InvalidOperationException($"Gate {ability} returned no authorization result.");
        }

        if (user is not null
            && services.GetService<RBACOptions>() is { PermissionsAsGates: true }
            && services.GetService<IRBAC<TUser>>() is { } permissions)
        {
            return await permissions.ForUser(user).HasPermissionAsync(ability.Value);
        }

        return null;
    }
}

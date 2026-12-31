using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace LaraSharp.Auth;

public static class TokenAbilityExtensions
{
    public static TBuilder RequireAbilities<TBuilder>(this TBuilder builder, params string[] abilities) where TBuilder : IEndpointConventionBuilder
        => RequireTokenAbilities(builder, abilities, requireAll: true);

    public static TBuilder RequireAnyAbility<TBuilder>(this TBuilder builder, params string[] abilities) where TBuilder : IEndpointConventionBuilder
        => RequireTokenAbilities(builder, abilities, requireAll: false);

    private static TBuilder RequireTokenAbilities<TBuilder>(TBuilder builder, string[] abilities, bool requireAll) where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(abilities);
        var required = abilities.ToArray();

        if (required.Length == 0 || required.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Specify at least one ability and use a nonblank name for each ability.", nameof(abilities));
        }

        return builder.RequireAuthorization(new AbilityAuthorization(required, requireAll));
    }

    private sealed class AbilityAuthorization(string[] required, bool requireAll) : AuthorizeAttribute, IAuthorizationRequirementData
    {
        public IEnumerable<IAuthorizationRequirement> GetRequirements()
        {
            yield return new AssertionRequirement(context =>
                context.Resource is HttpContext request && ReferenceEquals(context.User, request.User) &&
                (requireAll
                    ? required.All(ability => ApiIdentity.TokenCan(request, ability))
                    : required.Any(ability => ApiIdentity.TokenCan(request, ability))));
        }
    }
}

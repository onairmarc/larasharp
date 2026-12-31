using Microsoft.AspNetCore.Builder;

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

        return builder.RequireAuthorization(new EndpointAuthorization(context =>
        {
            if (ApiIdentity.CurrentToken(context) is not { } token)
            {
                return ApiIdentity.IsFirstPartySession(context);
            }

            return requireAll ? required.All(token.Can) : required.Any(token.Can);
        }));
    }
}

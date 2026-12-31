using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

internal sealed record ApiIdentity(string UserIdClaimType, PersonalAccessToken Token)
{
    private const string BindingClaim = "LaraSharp.ApiToken.Binding";
    internal const string ApiScheme = "LaraSharp.Api";
    internal const string TokenScheme = "LaraSharp.ApiToken";

    // Claims transformations can clone an identity, so bind the token to a request-specific claim.
    private readonly string _binding = Guid.NewGuid().ToString("N");

    internal static async Task<ClaimsIdentity?> CreateAsync<TUser>(SignInManager<TUser> signIn, TUser user) where TUser : Authenticatable
    {
        var principal = await signIn.CreateUserPrincipalAsync(user);
        if (SelectedIdentity(principal) is not { } selected)
        {
            return null;
        }

        var claims = signIn.Options.ClaimsIdentity;

        return new ClaimsIdentity(selected.Claims, TokenScheme, claims.UserNameClaimType, claims.RoleClaimType);
    }

    internal ClaimsPrincipal Bind(HttpContext context, ClaimsIdentity identity)
    {
        identity.AddClaim(new Claim(BindingClaim, _binding));
        context.Features.Set(this);

        return new ClaimsPrincipal(identity);
    }

    internal static PersonalAccessToken? CurrentToken(HttpContext? context)
    {
        if (context?.Features.Get<ApiIdentity>() is not { } current)
        {
            return null;
        }

        return current.Matches(context.User) ? current.Token : null;
    }

    private bool Matches(ClaimsPrincipal principal)
        => SelectedIdentity(principal, TokenScheme) is { } identity &&
           identity.HasClaim(BindingClaim, _binding) &&
           identity.FindFirst(UserIdClaimType)?.Value == Token.UserId.ToString(CultureInfo.InvariantCulture);

    internal static bool TokenCan(HttpContext context, string ability)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ability);

        return CurrentToken(context)?.Can(ability) ?? IsFirstPartySession(context);
    }

    internal static bool IsFirstPartySession(HttpContext context)
    {
        if (SelectedIdentity(context.User, IdentityConstants.ApplicationScheme) is null)
        {
            return false;
        }

        var options = context.RequestServices.GetService<ApiTokenSettings>();

        return options is null || StatefulApi.IsFirstParty(context.Request, options);
    }

    private static ClaimsIdentity? SelectedIdentity(ClaimsPrincipal principal, string? scheme = null)
    {
        // ASP.NET Core merges identities from all successful policy schemes.
        if (principal.Identity is not ClaimsIdentity { IsAuthenticated: true } selected ||
            (scheme is not null && selected.AuthenticationType != scheme))
        {
            return null;
        }

        return principal.Identities.Any(identity => identity.IsAuthenticated && identity != selected) ? null : selected;
    }
}

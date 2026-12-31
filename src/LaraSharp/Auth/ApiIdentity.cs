using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

internal sealed record ApiIdentity(string Binding, string UserIdClaimType, PersonalAccessToken Token)
{
    private const string BindingClaim = "LaraSharp.ApiToken.Binding";
    internal const string ApiScheme = "LaraSharp.Api";
    internal const string TokenScheme = "LaraSharp.ApiToken";

    internal static async Task<ClaimsPrincipal> CreateAsync<TUser>(HttpContext context, SignInManager<TUser> signIn,
        TUser user, PersonalAccessToken token) where TUser : Authenticatable
    {
        var principal = await signIn.CreateUserPrincipalAsync(user);
        var identity = new ClaimsIdentity(principal.Claims, TokenScheme,
            signIn.Options.ClaimsIdentity.UserNameClaimType, signIn.Options.ClaimsIdentity.RoleClaimType);
        // Claims transformations can clone the identity. Bind its claims to this authentication only.
        var binding = Guid.NewGuid().ToString("N");
        identity.AddClaim(new Claim(BindingClaim, binding));
        context.Features.Set(new ApiIdentity(binding, signIn.Options.ClaimsIdentity.UserIdClaimType, token));

        return new ClaimsPrincipal(identity);
    }

    internal static PersonalAccessToken? CurrentToken(HttpContext? context)
    {
        if (context?.Features.Get<ApiIdentity>() is not { } current ||
            SelectedIdentity(context.User, TokenScheme) is not { } identity ||
            !identity.HasClaim(BindingClaim, current.Binding) ||
            identity.FindFirst(current.UserIdClaimType)?.Value != current.Token.UserId.ToString(CultureInfo.InvariantCulture))
        {
            return null;
        }

        return current.Token;
    }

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

        var options = context.RequestServices.GetService<ApiTokenOptions>();

        return options is null || StatefulApi.IsFirstParty(context.Request, options);
    }

    private static ClaimsIdentity? SelectedIdentity(ClaimsPrincipal principal, string scheme)
    {
        // ASP.NET Core merges identities from all successful policy schemes.
        if (principal.Identity is not ClaimsIdentity selected || selected.AuthenticationType != scheme)
        {
            return null;
        }

        return principal.Identities.Any(identity => identity.IsAuthenticated && identity != selected) ? null : selected;
    }
}

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

internal sealed record ApiIdentity(ClaimsIdentity Identity, PersonalAccessToken Token)
{
    internal const string ApiScheme = "LaraSharp.Api";
    internal const string TokenScheme = "LaraSharp.ApiToken";

    internal static async Task<ClaimsPrincipal> CreateAsync<TUser>(HttpContext context, SignInManager<TUser> signIn,
        TUser user, PersonalAccessToken token) where TUser : Authenticatable
    {
        var principal = await signIn.CreateUserPrincipalAsync(user);
        var identity = new ClaimsIdentity(principal.Claims, TokenScheme,
            signIn.Options.ClaimsIdentity.UserNameClaimType, signIn.Options.ClaimsIdentity.RoleClaimType);
        context.Features.Set(new ApiIdentity(identity, token));

        return new ClaimsPrincipal(identity);
    }

    internal static PersonalAccessToken? CurrentToken(HttpContext? context)
    {
        // Authenticating a scheme doesn't guarantee that authorization selected its principal.
        if (context?.Features.Get<ApiIdentity>() is not { } current || context.User.Identity != current.Identity)
        {
            return null;
        }

        var mixed = context.User.Identities.Any(identity => identity.IsAuthenticated && identity != current.Identity);

        return mixed ? null : current.Token;
    }

    internal static bool TokenCan(HttpContext context, string ability)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ability);

        return CurrentToken(context)?.Can(ability) ?? IsFirstPartySession(context);
    }

    internal static bool IsFirstPartySession(HttpContext context)
    {
        if (context.User.Identity?.AuthenticationType != IdentityConstants.ApplicationScheme ||
            context.User.Identities.Any(identity => identity.AuthenticationType == TokenScheme))
        {
            return false;
        }

        var options = context.RequestServices.GetService<ApiTokenOptions>();

        return options is null || StatefulApi.IsFirstParty(context.Request, options);
    }
}
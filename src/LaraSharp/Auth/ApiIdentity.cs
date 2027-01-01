using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

internal sealed class ApiIdentity
{
    private const string BindingClaim = "LaraSharp.ApiToken.Binding";
    private const string ServiceAccountClaim = "LaraSharp.ApiToken.ServiceAccountId";
    internal const string ApiScheme = "LaraSharp.Api";
    internal const string TokenScheme = "LaraSharp.ApiToken";

    private readonly ClaimsIdentity _identity;
    private readonly string _ownerClaimType;
    private readonly ServiceAccount? _account;

    private ApiIdentity(ClaimsIdentity source, ClaimsIdentityOptions claims)
    {
        _identity = new ClaimsIdentity(source.Claims, TokenScheme, claims.UserNameClaimType, claims.RoleClaimType);
        _ownerClaimType = claims.UserIdClaimType;
    }

    internal ApiIdentity(ServiceAccount account)
    {
        _account = account;
        _ownerClaimType = ServiceAccountClaim;
        _identity = new ClaimsIdentity([
            new Claim(ServiceAccountClaim, account.Id.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Name, account.Name)
        ], TokenScheme);
    }

    internal static async Task<ApiIdentity?> CreateAsync<TUser>(SignInManager<TUser> signIn, TUser user) where TUser : Authenticatable
    {
        var principal = await signIn.CreateUserPrincipalAsync(user);
        var selected = SelectedIdentity(principal);

        return selected is null ? null : new ApiIdentity(selected, signIn.Options.ClaimsIdentity);
    }

    internal ClaimsPrincipal Bind(HttpContext context, PersonalAccessToken token)
    {
        // Claims transformations can clone an identity, so bind the token to a request-specific claim.
        var binding = new TokenBinding(_ownerClaimType, token, _account);
        _identity.AddClaim(new Claim(BindingClaim, binding.Id));
        context.Features.Set(binding);

        return new ClaimsPrincipal(_identity);
    }

    internal static PersonalAccessToken? CurrentToken(HttpContext? context)
        => CurrentBinding(context)?.Token;

    internal static ServiceAccount? CurrentServiceAccount(HttpContext context)
        => CurrentBinding(context)?.Account;

    internal static (PersonalAccessToken Token, ServiceAccount? Account)? CurrentBinding(HttpContext? context)
    {
        if (context?.Features.Get<TokenBinding>() is not { } binding ||
            SelectedIdentity(context.User) is not { AuthenticationType: TokenScheme } identity)
        {
            return null;
        }

        return binding.Matches(identity) ? (binding.Token, binding.Account) : null;
    }

    private sealed record TokenBinding(string OwnerClaimType, PersonalAccessToken Token, ServiceAccount? Account)
    {
        internal string Id { get; } = Guid.NewGuid().ToString("N");

        internal bool Matches(ClaimsIdentity identity)
            => identity.HasClaim(BindingClaim, Id) && Account?.Id == Token.ServiceAccountId &&
               (Token.UserId ?? Token.ServiceAccountId) is { } ownerId &&
               identity.FindFirst(OwnerClaimType)?.Value == ownerId.ToString(CultureInfo.InvariantCulture);
    }

    internal static bool TokenCan(HttpContext context, string ability)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ability);

        return CurrentToken(context)?.Can(ability) ?? IsFirstPartySession(context);
    }

    internal static bool IsFirstPartySession(HttpContext context)
    {
        if (SelectedIdentity(context.User)?.AuthenticationType != IdentityConstants.ApplicationScheme)
        {
            return false;
        }

        var options = context.RequestServices.GetService<ApiTokenSettings>();

        return options is null || StatefulApi.IsFirstParty(context.Request, options);
    }

    private static ClaimsIdentity? SelectedIdentity(ClaimsPrincipal principal)
    {
        // ASP.NET Core merges identities from all successful policy schemes.
        if (principal.Identity is not ClaimsIdentity { IsAuthenticated: true } selected)
        {
            return null;
        }

        return principal.Identities.Any(identity => identity.IsAuthenticated && identity != selected) ? null : selected;
    }
}

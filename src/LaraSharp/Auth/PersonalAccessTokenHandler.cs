using System.Globalization;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LaraSharp.Auth;

internal sealed class PersonalAccessTokenHandler<TUser>(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ApiTokens<TUser> tokens,
    SignInManager<TUser> signIn)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder) where TUser : Authenticatable
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        const string prefix = "Bearer ";
        var headers = Request.Headers.Authorization;

        if (headers.Count != 1 || headers[0] is not { } header || !header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var cancellation = Context.RequestAborted;
        var token = await tokens.VerifyCredentialAsync(header[prefix.Length..], cancellation);

        if (token is null || await ResolveOwnerAsync(token) is not { } identity)
        {
            return AuthenticateResult.Fail("Invalid access token.");
        }

        // Revocation or a newer request may have won while we resolved the owner.
        var current = await tokens.RecordUsageAsync(token, cancellation);

        if (current is null)
        {
            return AuthenticateResult.Fail("Invalid access token.");
        }

        var principal = identity.Bind(Context, current);

        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    private async Task<ApiIdentity?> ResolveOwnerAsync(PersonalAccessToken token)
    {
        if (token.ServiceAccountId is { } accountId)
        {
            var account = await tokens.FindEnabledAccountAsync(accountId, Context.RequestAborted);

            return account is null ? null : new ApiIdentity(account);
        }

        var owner = await signIn.UserManager.FindByIdAsync(token.UserId!.Value.ToString(CultureInfo.InvariantCulture));

        return owner is null ? null : await ApiIdentity.CreateAsync(signIn, owner);
    }
}

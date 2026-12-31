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

        var token = await tokens.VerifyCredentialAsync(header[prefix.Length..], Context.RequestAborted);

        if (token is null ||
            await signIn.UserManager.FindByIdAsync(token.UserId.ToString(CultureInfo.InvariantCulture)) is not { } user ||
            await ApiIdentity.CreateAsync(signIn, user) is not { } identity ||
            await tokens.RecordUsageAsync(token, Context.RequestAborted) is not { } used)
        {
            return AuthenticateResult.Fail("Invalid access token.");
        }

        var principal = new ApiIdentity(signIn.Options.ClaimsIdentity.UserIdClaimType, used).Bind(Context, identity);

        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }
}

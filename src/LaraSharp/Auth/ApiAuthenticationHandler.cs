using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LaraSharp.Auth;

internal sealed class ApiAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ApiTokenSettings tokens)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // A token-only endpoint can inherit the combined scheme from its group.
        if (Context.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Any(data => data.AuthenticationSchemes == ApiIdentity.TokenScheme) == true)
        {
            return AuthenticateResult.NoResult();
        }

        if (StatefulApi.IsFirstParty(Request, tokens))
        {
            var session = await Context.AuthenticateAsync(IdentityConstants.ApplicationScheme);

            if (session.Succeeded)
            {
                return session;
            }
        }

        return await Context.AuthenticateAsync(ApiIdentity.TokenScheme);
    }
}

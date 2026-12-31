using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

public static class ApiAuthExtensions
{
    public static TBuilder RequireApiAuth<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
    {
        builder.Add(endpoint =>
        {
            endpoint.Metadata.Add(endpoint.ApplicationServices.GetService<ApiTokenOptions>() is null
                ? new AuthorizeAttribute()
                : new ApiAuthorization(ApiIdentity.ApiScheme));
        });

        return builder.DisableCookieRedirect();
    }

    public static TBuilder RequireApiToken<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
        => builder.RequireAuthorization(new ApiAuthorization(ApiIdentity.TokenScheme)).DisableCookieRedirect();

    // ASP.NET Core combines schemes from all policies. An unrelated scheme must never satisfy an API credential requirement.
    private sealed class ApiAuthorization : AuthorizeAttribute, IAuthorizationRequirementData
    {
        internal ApiAuthorization(string scheme) => AuthenticationSchemes = scheme;

        public IEnumerable<IAuthorizationRequirement> GetRequirements()
        {
            yield return new AssertionRequirement(context => context.Resource is HttpContext request &&
                ReferenceEquals(request.User, context.User) && (ApiIdentity.CurrentToken(request) is not null ||
                    AuthenticationSchemes == ApiIdentity.ApiScheme && ApiIdentity.IsFirstPartySession(request)));
        }
    }
}

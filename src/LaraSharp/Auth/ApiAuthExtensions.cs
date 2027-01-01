using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

public static class ApiAuthExtensions
{
    public static TBuilder RequireUser<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
        => builder.RequireAuthorization(EndpointAuthorization.ForIdentity(),
            new EndpointAuthorization(context => ApiIdentity.CurrentServiceAccount(context) is null));

    public static TBuilder RequireServiceAccount<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
        => builder.RequireApiToken().RequireAuthorization(new EndpointAuthorization(context => ApiIdentity.CurrentServiceAccount(context) is not null));

    public static TBuilder RequireApiAuth<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
    {
        builder.Add(endpoint =>
        {
            endpoint.Metadata.Add(endpoint.ApplicationServices.GetService<ApiTokenSettings>() is null
                ? new AuthorizeAttribute()
                : new EndpointAuthorization(HasApiCredentials) { AuthenticationSchemes = ApiIdentity.ApiScheme });
        });

        return builder.DisableCookieRedirect();
    }

    public static TBuilder RequireApiToken<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
        => builder.RequireAuthorization(new EndpointAuthorization(HasToken) { AuthenticationSchemes = ApiIdentity.TokenScheme })
            .DisableCookieRedirect();

    // ASP.NET Core combines schemes from all policies. An unrelated scheme must never satisfy an API credential requirement.
    private static bool HasApiCredentials(HttpContext context)
        => HasToken(context) || ApiIdentity.IsFirstPartySession(context);

    private static bool HasToken(HttpContext context)
        => ApiIdentity.CurrentToken(context) is not null;
}

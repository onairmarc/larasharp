using Microsoft.AspNetCore.Builder;

namespace LaraSharp.Auth;

public static class ApiAuthExtensions
{
    public static TBuilder RequireApiAuth<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
        => builder.RequireAuthorization().DisableCookieRedirect();
}

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

public static class GuestExtensions
{
    public static TBuilder Guest<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
    {
        builder.AllowAnonymous();
        builder.Add(endpoint =>
        {
            var next = endpoint.RequestDelegate!;
            endpoint.RequestDelegate = context =>
            {
                var identity = context.RequestServices.GetRequiredService<RequestIdentity>();

                return identity.SignedIn()
                    ? Results.LocalRedirect(identity.AuthenticatedPath).ExecuteAsync(context)
                    : next(context);
            };
        });

        return builder;
    }
}

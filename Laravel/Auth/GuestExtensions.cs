using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Auth;

internal sealed record GuestRedirect(string Path);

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
                if (context.User.Identity?.IsAuthenticated != true)
                {
                    return next(context);
                }

                var redirect = context.RequestServices.GetRequiredService<GuestRedirect>();
                return Results.LocalRedirect(redirect.Path).ExecuteAsync(context);
            };
        });
        return builder;
    }
}

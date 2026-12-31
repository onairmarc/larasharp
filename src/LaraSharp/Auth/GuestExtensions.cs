using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

internal sealed record GuestRedirect(string Path, Func<bool> IsGuest);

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
                var redirect = context.RequestServices.GetRequiredService<GuestRedirect>();

                return redirect.IsGuest()
                    ? next(context)
                    : Results.LocalRedirect(redirect.Path).ExecuteAsync(context);
            };
        });

        return builder;
    }
}
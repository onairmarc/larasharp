using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth.Middleware;

internal sealed class ValidateCsrfToken(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (IsReadRequest(context.Request.Method) || context.GetEndpoint() is not { } endpoint)
        {
            return next(context);
        }

        var policy = endpoint.Metadata.GetMetadata<IAntiforgeryMetadata>();

        // ASP.NET Core validates only endpoints that explicitly request it.
        return policy?.RequiresValidation switch
        {
            false => next(context),
            true => ValidateAsync(context, context.Features.Get<IAntiforgeryValidationFeature>()),
            null when ApiIdentity.CurrentToken(context) is not null => next(context),
            null => ValidateAsync(context)
        };
    }

    private static bool IsReadRequest(string method)
        => HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

    private async Task ValidateAsync(HttpContext context, IAntiforgeryValidationFeature? validation = null)
    {
        var valid = validation?.IsValid
                    ?? await context.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(context);

        if (!valid)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;

            return;
        }

        await next(context);
    }
}

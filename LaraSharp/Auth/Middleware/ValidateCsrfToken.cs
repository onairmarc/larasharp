using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth.Middleware;

internal sealed class ValidateCsrfToken(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!await IsValidAsync(context))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        await next(context);
    }

    private static async ValueTask<bool> IsValidAsync(HttpContext context)
    {
        var method = context.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            return true;
        }

        var endpoint = context.GetEndpoint();
        var metadata = endpoint?.Metadata.GetMetadata<IAntiforgeryMetadata>();
        if (endpoint is null || metadata?.RequiresValidation == false)
        {
            return true;
        }

        // Native middleware already checked endpoints that explicitly requested validation.
        if (metadata is not null && context.Features.Get<IAntiforgeryValidationFeature>() is { } validation)
        {
            return validation.IsValid;
        }

        return await context.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(context);
    }
}

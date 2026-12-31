using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth.Middleware;

internal sealed class ValidateCsrfToken(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            return next(context);
        }

        var endpoint = context.GetEndpoint();
        var metadata = endpoint?.Metadata.GetMetadata<IAntiforgeryMetadata>();
        if (endpoint is null || metadata?.RequiresValidation == false)
        {
            return next(context);
        }

        // ASP.NET Core validates only endpoints that explicitly request it.
        var validation = metadata is null ? null : context.Features.Get<IAntiforgeryValidationFeature>();
        return ValidateAsync(context, validation);
    }

    private async Task ValidateAsync(HttpContext context, IAntiforgeryValidationFeature? validation)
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

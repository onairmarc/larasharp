using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace LaraSharp.Auth.Access;

internal sealed class AuthorizationExceptionHandler : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not AuthorizationException denial)
        {
            return ValueTask.FromResult(false);
        }

        httpContext.Response.StatusCode = denial.StatusCode;

        return ValueTask.FromResult(true);
    }
}

namespace Laravel.ExampleApp;

public sealed class ExampleMiddleware : IMiddleware
{
    public Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        context.Response.Headers["X-Example"] = "route middleware";
        return next(context);
    }
}
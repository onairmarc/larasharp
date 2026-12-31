namespace LaraSharp.ExampleApp.Http.Middleware;

public sealed class ExampleMiddleware : IMiddleware
{
    public Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        context.Response.Headers["X-Example"] = "route middleware";

        return next(context);
    }
}

public sealed class ExampleMiddleware1 : IMiddleware
{
    public Task InvokeAsync(HttpContext context, RequestDelegate next)
        => next(context);
}

public sealed class ExampleMiddleware2 : IMiddleware
{
    public Task InvokeAsync(HttpContext context, RequestDelegate next)
        => next(context);
}

public sealed class ExampleMiddleware3 : IMiddleware
{
    public Task InvokeAsync(HttpContext context, RequestDelegate next)
        => next(context);
}

public sealed class ExampleMiddleware4 : IMiddleware
{
    public Task InvokeAsync(HttpContext context, RequestDelegate next)
        => next(context);
}
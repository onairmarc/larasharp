using System.Net;
using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class RouteMiddlewareTests
{
    [Fact]
    public async Task Middleware_RegisteredRoutes_ExecutesInOrderAndIsolatesSiblings()
    {
        var builder = Application.Configure([]).WithRoutes<MiddlewareRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        builder.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        builder.NativeBuilder.Services.AddScoped<InnerMiddleware>();
        builder.NativeBuilder.Services.AddScoped<LocalMiddleware>();
        await using var app = builder.Build();
        app.MapGet("/native", () => "native");
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

        foreach (var path in new[] { "/group/inner/delegate", "/group/inner/mvc" })
        {
            using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal("outer,in,inner,in,local,in,handler,local,out,inner,out,outer,out",
                Assert.Single(response.Headers.GetValues("X-Trace")));
        }
        using var sibling = await client.GetAsync("/group/sibling", TestContext.Current.CancellationToken);
        Assert.Equal("outer,in,handler,outer,out", Assert.Single(sibling.Headers.GetValues("X-Trace")));
        using var native = await client.GetAsync("/native", TestContext.Current.CancellationToken);
        Assert.False(native.Headers.Contains("X-Trace"));
        using var outside = await client.GetAsync("/outside", TestContext.Current.CancellationToken);
        Assert.False(outside.Headers.Contains("X-Trace"));
    }

    [Fact]
    public async Task Middleware_ScopedDependency_IsSharedWithinRequestAndDiffersBetweenRequests()
    {
        var builder = Application.Configure([]).WithRoutes<MiddlewareRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        builder.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        builder.NativeBuilder.Services.AddScoped<InnerMiddleware>();
        builder.NativeBuilder.Services.AddScoped<LocalMiddleware>();
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        using var first = await client.GetAsync("/group/inner/delegate", TestContext.Current.CancellationToken);
        using var second = await client.GetAsync("/group/inner/delegate", TestContext.Current.CancellationToken);
        Assert.NotEqual(Assert.Single(first.Headers.GetValues("X-Scope")), Assert.Single(second.Headers.GetValues("X-Scope")));
    }

    [Fact]
    public async Task Middleware_ShortCircuit_DoesNotExecuteHandler()
    {
        var builder = Application.Configure([]).WithRoutes<FailureRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddTransient<ShortCircuitMiddleware>();
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/short", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Middleware_AfterBuild_RegistrationsAreFrozen()
    {
        var holder = new MvcRouteTests.RouteHolder();
        var builder = Application.Configure([]).WithRoutes<MvcRouteTests.CapturedRoutes>();
        builder.NativeBuilder.Services.AddSingleton(holder);
        await using var app = builder.Build();
        Assert.Throws<InvalidOperationException>(() => holder.Router!.Middleware<OuterMiddleware>());
        Assert.Throws<InvalidOperationException>(() => holder.Registration!.Middleware<OuterMiddleware>());
    }

    [Fact]
    public async Task Middleware_SeparateHosts_DoNotShareRegistrations()
    {
        var first = Application.Configure([]).WithRoutes<MiddlewareRoutes>();
        var second = Application.Configure([]).WithRoutes<MvcRouteTests.CapturedRoutes>();
        first.NativeBuilder.WebHost.UseTestServer();
        first.NativeBuilder.Services.AddScoped<TraceState>();
        first.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        first.NativeBuilder.Services.AddScoped<InnerMiddleware>();
        first.NativeBuilder.Services.AddScoped<LocalMiddleware>();
        second.NativeBuilder.WebHost.UseTestServer();
        second.NativeBuilder.Services.AddSingleton<MvcRouteTests.RouteHolder>();
        await using var app1 = first.Build();
        await using var app2 = second.Build();
        await Task.WhenAll(app1.StartAsync(TestContext.Current.CancellationToken), app2.StartAsync(TestContext.Current.CancellationToken));
        using var client1 = app1.GetTestClient();
        using var client2 = app2.GetTestClient();
        using var response1 = await client1.GetAsync("/group/sibling", TestContext.Current.CancellationToken);
        using var response2 = await client2.GetAsync("/captured", TestContext.Current.CancellationToken);
        Assert.True(response1.Headers.Contains("X-Trace"));
        Assert.False(response2.Headers.Contains("X-Trace"));
    }

    [Fact]
    public async Task Middleware_RequestCancellation_ReachesHandlerAndMiddleware()
    {
        var builder = Application.Configure([]).WithRoutes<FailureRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddSingleton<CancellationProbe>();
        builder.NativeBuilder.Services.AddTransient<ObserveCancellationMiddleware>();
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var request = client.GetAsync("/wait", cancellation.Token);
        var probe = app.Services.GetRequiredService<CancellationProbe>();
        await probe.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        await probe.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("/missing", typeof(InvalidOperationException), null)]
    [InlineData("/middleware-error", typeof(InvalidOperationException), "middleware")]
    [InlineData("/controller-error", typeof(InvalidOperationException), "controller")]
    [InlineData("/cancel", typeof(OperationCanceledException), null)]
    public async Task Middleware_Failure_Propagates(string path, Type exceptionType, string? message)
    {
        var builder = Application.Configure([]).WithRoutes<FailureRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddTransient<ThrowMiddleware>();
        builder.NativeBuilder.Services.AddTransient<CancelMiddleware>();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        var error = await Record.ExceptionAsync(() => client.GetAsync(path, TestContext.Current.CancellationToken));
        Assert.NotNull(error);
        Assert.IsAssignableFrom(exceptionType, error);
        if (message is not null)
        {
            Assert.Equal(message, error.Message);
        }
    }

    public sealed class MiddlewareRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/outside", () => "outside");
            routes.Group("/group", group =>
            {
                group.Get("/sibling", (TraceState state) =>
                {
                    state.Events.Add("handler");
                    return Results.NoContent();
                });
                group.Group("/inner", inner =>
                {
                    inner.Get("/delegate", (TraceState state) =>
                        {
                            state.Events.Add("handler");
                            return Results.NoContent();
                        })
                        .Middleware<LocalMiddleware>().Name("delegate");
                    inner.GetAction<MiddlewareController, IActionResult>("/mvc", controller => controller.Show())
                        .Middleware<LocalMiddleware>().Name("mvc");
                    inner.Middleware<InnerMiddleware>();
                });
                group.Middleware<OuterMiddleware>();
            });
        }
    }

    public sealed class FailureRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/short", (Func<string>)(() => throw new InvalidOperationException("Handler ran."))).Middleware<ShortCircuitMiddleware>();
            routes.Get("/missing", () => "missing").Middleware<MissingMiddleware>();
            routes.Get("/middleware-error", () => "error").Middleware<ThrowMiddleware>();
            routes.GetAction<MiddlewareController, IActionResult>("/controller-error", controller => controller.Fail()).Middleware<CancelMiddleware>();
            routes.Get("/cancel", (Func<string>)(() => throw new OperationCanceledException())).Middleware<CancelMiddleware>();
            routes.Get("/wait", async (HttpContext context, [FromServices] CancellationProbe probe) =>
            {
                probe.Started.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
            }).Middleware<ObserveCancellationMiddleware>();
        }
    }

    public sealed class TraceState
    {
        public List<string> Events { get; } = [];
        public Guid Id { get; } = Guid.NewGuid();
    }

    public sealed class CancellationProbe
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public sealed class ObserveCancellationMiddleware(CancellationProbe probe) : IMiddleware
    {
        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            try
            {
                await next(context);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                probe.Cancelled.TrySetResult();
                throw;
            }
        }
    }

    public sealed class OuterMiddleware(TraceState state) : IMiddleware
    {
        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            state.Events.Add("outer");
            state.Events.Add("in");
            await next(context);
            state.Events.Add("outer");
            state.Events.Add("out");
            context.Response.Headers["X-Trace"] = string.Join(",", state.Events);
            context.Response.Headers["X-Scope"] = state.Id.ToString();
        }
    }

    public sealed class InnerMiddleware(TraceState state) : IMiddleware
    {
        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            state.Events.Add("inner");
            state.Events.Add("in");
            await next(context);
            state.Events.Add("inner");
            state.Events.Add("out");
        }
    }

    public sealed class LocalMiddleware(TraceState state) : IMiddleware
    {
        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            state.Events.Add("local");
            state.Events.Add("in");
            await next(context);
            state.Events.Add("local");
            state.Events.Add("out");
        }
    }

    public sealed class ShortCircuitMiddleware : IMiddleware
    {
        public Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
    }

    public sealed class MissingMiddleware : IMiddleware
    {
        public Task InvokeAsync(HttpContext context, RequestDelegate next) => next(context);
    }

    public sealed class ThrowMiddleware : IMiddleware
    {
        public Task InvokeAsync(HttpContext context, RequestDelegate next) => throw new InvalidOperationException("middleware");
    }

    public sealed class CancelMiddleware : IMiddleware
    {
        public Task InvokeAsync(HttpContext context, RequestDelegate next) => next(context);
    }
}

public sealed class MiddlewareController(RouteMiddlewareTests.TraceState state) : ControllerBase
{
    public IActionResult Show()
    {
        state.Events.Add("handler");
        return NoContent();
    }

    public IActionResult Fail() => throw new InvalidOperationException("controller");
}
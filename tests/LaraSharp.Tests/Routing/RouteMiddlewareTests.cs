using System.Net;
using LaraSharp.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests;

public class RouteMiddlewareTests
{
    [Fact]
    public async Task GroupMiddleware_OnlyRunsForMembersAndSelectedMethod()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddTransient<ShortCircuitMiddleware>();

        await using var app = await builder.BuildAsync();
        app.Routes.Prefix("/api/{tenant}").WithMiddleware<ShortCircuitMiddleware>()
            .Group(group => group.Get("/member", () => "member"));
        app.Routes.Get("/api/acme/other", () => "other");

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var member = await client.GetAsync("/api/acme/member", TestContext.Current.CancellationToken);
        using var other = await client.GetAsync("/api/acme/other", TestContext.Current.CancellationToken);
        using var missing = await client.GetAsync("/api/acme/missing", TestContext.Current.CancellationToken);
        using var wrongMethod = await client.PostAsync("/api/acme/member", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, member.StatusCode);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);
    }

    [Fact]
    public async Task GroupMiddleware_ReplacementAndExclusionsApplyAcrossNestedGroups()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        builder.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        builder.NativeBuilder.Services.AddScoped<InnerMiddleware>();
        builder.NativeBuilder.Services.AddScoped<LocalMiddleware>();

        await using var app = await builder.BuildAsync();
        app.Routes.Prefix("/api").WithMiddleware<OuterMiddleware>().WithMiddleware<InnerMiddleware>()
            .WithMiddleware<MissingMiddleware>().Group(outer =>
            {
                outer.Prefix("/nested").ReplaceMiddleware<InnerMiddleware, LocalMiddleware>()
                    .WithoutMiddleware<MissingMiddleware>().Group(inner =>
                    {
                        inner.Get("/excluded", (TraceState state) =>
                            {
                                state.Events.Add("handler");

                                return Results.NoContent();
                            }).WithoutMiddleware<LocalMiddleware>().WithMiddleware<ShortCircuitMiddleware>()
                            .WithoutMiddleware<ShortCircuitMiddleware>();
                        inner.Get("/included", (TraceState state) =>
                        {
                            state.Events.Add("handler");

                            return Results.NoContent();
                        });
                    });
            });

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var excluded = await client.GetAsync("/api/nested/excluded", TestContext.Current.CancellationToken);
        using var included = await client.GetAsync("/api/nested/included", TestContext.Current.CancellationToken);
        Assert.Equal("outer,in,handler,outer,out", Assert.Single(excluded.Headers.GetValues("X-Trace")));
        Assert.Equal("outer,in,local,in,handler,local,out,outer,out", Assert.Single(included.Headers.GetValues("X-Trace")));
    }

    [Fact]
    public async Task GroupMiddleware_RunsAfterNativeAuthorization()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        builder.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        builder.NativeBuilder.Services.AddAuthorizationBuilder().AddPolicy("observed", policy =>
            policy.RequireAssertion(context =>
            {
                var http = (HttpContext)context.Resource!;
                http.RequestServices.GetRequiredService<TraceState>().Events.Add("authorization");

                return true;
            }));

        await using var app = await builder.BuildAsync();
        app.Routes.WithMiddleware<OuterMiddleware>().Group(group =>
            group.Get("/authorized", (TraceState state) =>
            {
                state.Events.Add("handler");

                return Results.NoContent();
            }).RequireAuthorization("observed"));

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var response = await client.GetAsync("/authorized", TestContext.Current.CancellationToken);
        Assert.Equal("authorization,outer,in,handler,outer,out", Assert.Single(response.Headers.GetValues("X-Trace")));
    }

    [Fact]
    public async Task RouteMiddleware_ExcludesLocalShortCircuit()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddTransient<ShortCircuitMiddleware>();

        await using var app = await builder.BuildAsync();
        app.NativeApp.MapGet("/allowed", () => "allowed")
            .WithMiddleware<ShortCircuitMiddleware>().WithoutMiddleware<ShortCircuitMiddleware>();

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var response = await client.GetAsync("/allowed", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Group_AfterBuild_PropagatesCallbackFailureWithoutRollingBackRoutes()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = await builder.BuildAsync();

        Assert.Throws<InvalidOperationException>(() => app.Routes.Prefix("/api").Group(group =>
        {
            group.Get("/mapped", () => "mapped");

            throw new InvalidOperationException("mapping");
        }));

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();
        Assert.Equal("mapped", await client.GetStringAsync("/api/mapped", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReplaceMiddleware_RouteLocal_PreservesPositionAndIgnoresMissingType()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        builder.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        builder.NativeBuilder.Services.AddScoped<InnerMiddleware>();
        builder.NativeBuilder.Services.AddScoped<LocalMiddleware>();
        builder.NativeBuilder.Services.AddScoped<FourthMiddleware>();

        await using var app = await builder.BuildAsync();
        app.NativeApp.MapGet("/item", (TraceState state) =>
            {
                state.Events.Add("handler");

                return Results.NoContent();
            }).WithMiddleware<OuterMiddleware>().WithMiddleware<InnerMiddleware>().WithMiddleware<FourthMiddleware>()
            .ReplaceMiddleware<MissingMiddleware, ShortCircuitMiddleware>()
            .ReplaceMiddleware<InnerMiddleware, MissingMiddleware>()
            .WithoutMiddleware<MissingMiddleware>()
            .ReplaceMiddleware<MissingMiddleware, LocalMiddleware>();

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var response = await client.GetAsync("/item", TestContext.Current.CancellationToken);

        Assert.Equal("outer,in,local,in,fourth,in,handler,fourth,out,local,out,outer,out",
            Assert.Single(response.Headers.GetValues("X-Trace")));
    }

    [Fact]
    public async Task ReplaceMiddleware_Route_ReplacesGroupMiddlewareOnlyForSelectedRoute()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        builder.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        builder.NativeBuilder.Services.AddScoped<InnerMiddleware>();
        builder.NativeBuilder.Services.AddScoped<LocalMiddleware>();
        builder.NativeBuilder.Services.AddScoped<FourthMiddleware>();

        await using var app = await builder.BuildAsync();
        app.Routes.Prefix("/api").WithMiddleware<OuterMiddleware>().WithMiddleware<InnerMiddleware>().WithMiddleware<FourthMiddleware>().Group(group =>
        {
            group.Get("/replaced", (TraceState state) =>
            {
                state.Events.Add("handler");

                return Results.NoContent();
            }).ReplaceMiddleware<InnerMiddleware, LocalMiddleware>();
            group.Get("/other", (TraceState state) =>
            {
                state.Events.Add("handler");

                return Results.NoContent();
            });
        });

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var replaced = await client.GetAsync("/api/replaced", TestContext.Current.CancellationToken);
        using var other = await client.GetAsync("/api/other", TestContext.Current.CancellationToken);

        Assert.Equal("outer,in,local,in,fourth,in,handler,fourth,out,local,out,outer,out", Assert.Single(replaced.Headers.GetValues("X-Trace")));
        Assert.Equal("outer,in,inner,in,fourth,in,handler,fourth,out,inner,out,outer,out", Assert.Single(other.Headers.GetValues("X-Trace")));
    }

    [Fact]
    public async Task ReplaceMiddleware_Group_ReplacesMembersOnly()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        builder.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        builder.NativeBuilder.Services.AddScoped<InnerMiddleware>();
        builder.NativeBuilder.Services.AddScoped<LocalMiddleware>();

        await using var app = await builder.BuildAsync();
        app.Routes.Prefix("/api").WithMiddleware<OuterMiddleware>().WithMiddleware<InnerMiddleware>().Group(group =>
        {
            group.Prefix("/special").ReplaceMiddleware<InnerMiddleware, LocalMiddleware>().Group(special =>
                special.Get("/item", (TraceState state) =>
                {
                    state.Events.Add("handler");

                    return Results.NoContent();
                }));
            group.Get("/other", (TraceState state) =>
            {
                state.Events.Add("handler");

                return Results.NoContent();
            });
        });

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var replaced = await client.GetAsync("/api/special/item", TestContext.Current.CancellationToken);
        using var missing = await client.GetAsync("/api/special/missing", TestContext.Current.CancellationToken);
        using var other = await client.GetAsync("/api/other", TestContext.Current.CancellationToken);

        Assert.Equal("outer,in,local,in,handler,local,out,outer,out", Assert.Single(replaced.Headers.GetValues("X-Trace")));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.False(missing.Headers.Contains("X-Trace"));
        Assert.Equal("outer,in,inner,in,handler,inner,out,outer,out", Assert.Single(other.Headers.GetValues("X-Trace")));
    }

    [Fact]
    public async Task ReplaceMiddleware_SameGroup_PreservesPosition()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        builder.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        builder.NativeBuilder.Services.AddScoped<InnerMiddleware>();
        builder.NativeBuilder.Services.AddScoped<LocalMiddleware>();
        builder.NativeBuilder.Services.AddScoped<FourthMiddleware>();

        await using var app = await builder.BuildAsync();
        app.Routes.Prefix("/api").WithMiddleware<OuterMiddleware>().WithMiddleware<InnerMiddleware>()
            .WithMiddleware<FourthMiddleware>().ReplaceMiddleware<InnerMiddleware, LocalMiddleware>()
            .Group(group => group.Get("/item", (TraceState state) =>
            {
                state.Events.Add("handler");

                return Results.NoContent();
            }));

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var response = await client.GetAsync("/api/item", TestContext.Current.CancellationToken);

        Assert.Equal("outer,in,local,in,fourth,in,handler,fourth,out,local,out,outer,out",
            Assert.Single(response.Headers.GetValues("X-Trace")));
    }

    [Fact]
    public async Task RouteMiddleware_ExcludesGroupMiddleware_AndPreservesOrder()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        builder.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        builder.NativeBuilder.Services.AddScoped<InnerMiddleware>();
        builder.NativeBuilder.Services.AddScoped<LocalMiddleware>();
        builder.NativeBuilder.Services.AddScoped<FourthMiddleware>();

        await using var app = await builder.BuildAsync();
        app.Routes.Prefix("/api").WithMiddleware<OuterMiddleware>().WithMiddleware<InnerMiddleware>().Group(group =>
        {
            group.Get("/selected", (TraceState state) =>
            {
                state.Events.Add("handler");

                return Results.NoContent();
            }).WithoutMiddleware<InnerMiddleware>().WithMiddleware<LocalMiddleware>().WithMiddleware<FourthMiddleware>();
            group.Get("/other", (TraceState state) =>
            {
                state.Events.Add("handler");

                return Results.NoContent();
            });
        });

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var selected = await client.GetAsync("/api/selected", TestContext.Current.CancellationToken);
        using var other = await client.GetAsync("/api/other", TestContext.Current.CancellationToken);
        using var missing = await client.GetAsync("/api/missing", TestContext.Current.CancellationToken);

        Assert.Equal("outer,in,local,in,fourth,in,handler,fourth,out,local,out,outer,out",
            Assert.Single(selected.Headers.GetValues("X-Trace")));
        Assert.Equal("outer,in,inner,in,handler,inner,out,outer,out", Assert.Single(other.Headers.GetValues("X-Trace")));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.False(missing.Headers.Contains("X-Trace"));
    }

    [Fact]
    public async Task RouteMiddleware_ShortCircuit_DoesNotExecuteHandler()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddTransient<ShortCircuitMiddleware>();

        await using var app = await builder.BuildAsync();
        app.NativeApp.MapGet("/blocked", (Func<string>)(() => throw new InvalidOperationException("Handler ran.")))
            .WithMiddleware<ShortCircuitMiddleware>();

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var response = await client.GetAsync("/blocked", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RouteMiddleware_ConventionalMiddleware_WrapsResponse()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = await builder.BuildAsync();
        app.NativeApp.MapGet("/conventional", () => "response").WithMiddleware<ConventionalMiddleware>();

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var response = await client.GetAsync("/conventional", TestContext.Current.CancellationToken);

        Assert.Equal("applied", Assert.Single(response.Headers.GetValues("X-Conventional")));
        Assert.Equal("response", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ApplicationGroup_Middleware_ExecutesInRegistrationOrder()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        builder.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        builder.NativeBuilder.Services.AddScoped<InnerMiddleware>();
        builder.NativeBuilder.Services.AddScoped<LocalMiddleware>();
        builder.NativeBuilder.Services.AddScoped<FourthMiddleware>();

        await using var app = await builder.BuildAsync();
        app.Routes.Prefix("/api").WithMiddleware<OuterMiddleware>().WithMiddleware<InnerMiddleware>()
            .WithMiddleware<LocalMiddleware>().WithMiddleware<FourthMiddleware>().Group(group =>
                group.Get("/order", (TraceState state) =>
                {
                    state.Events.Add("handler");

                    return Results.NoContent();
                }));

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var response = await client.GetAsync("/api/order", TestContext.Current.CancellationToken);

        Assert.Equal("outer,in,inner,in,local,in,fourth,in,handler,fourth,out,local,out,inner,out,outer,out",
            Assert.Single(response.Headers.GetValues("X-Trace")));
    }

    [Fact]
    public async Task ApplicationGroup_UnregisteredMiddleware_PropagatesNativeFailure()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = await builder.BuildAsync();
        app.Routes.Prefix("/api").WithMiddleware<MissingMiddleware>().Group(group => group.Get("/member", () => "member"));
        app.Routes.Get("/api/other", () => "other");

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var missing = await client.GetAsync("/api/missing", TestContext.Current.CancellationToken);
        using var other = await client.GetAsync("/api/other", TestContext.Current.CancellationToken);
        using var wrongMethod = await client.PostAsync("/api/member", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("/api/member", TestContext.Current.CancellationToken));
        Assert.Contains(nameof(MissingMiddleware), error.Message);
    }

    [Fact]
    public async Task ApplicationGroup_ShortCircuit_DoesNotExecuteEndpoint()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddTransient<ShortCircuitMiddleware>();

        await using var app = await builder.BuildAsync();
        app.Routes.Prefix("/api").WithMiddleware<ShortCircuitMiddleware>()
            .Group(group => group.Get("/blocked", (Func<string>)(() => throw new InvalidOperationException("Handler ran."))));

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.NativeApp.GetTestClient();

        using var response = await client.GetAsync("/api/blocked", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Middleware_RegisteredRoutes_ExecutesInOrderAndIsolatesSiblings()
    {
        var builder = Application.Configure([]).WithRoutes<MiddlewareRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<TraceState>();
        builder.NativeBuilder.Services.AddScoped<OuterMiddleware>();
        builder.NativeBuilder.Services.AddScoped<InnerMiddleware>();
        builder.NativeBuilder.Services.AddScoped<LocalMiddleware>();

        await using var app = (await builder.BuildAsync()).NativeApp;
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

        await using var app = (await builder.BuildAsync()).NativeApp;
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

        await using var app = (await builder.BuildAsync()).NativeApp;
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();

        using var response = await client.GetAsync("/short", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Middleware_AfterBuild_NativeEndpointConventionsRemainAvailable()
    {
        var holder = new MvcRouteTests.RouteHolder();
        var builder = Application.Configure([]).WithRoutes<MvcRouteTests.CapturedRoutes>();
        builder.NativeBuilder.Services.AddSingleton(holder);

        await using var app = (await builder.BuildAsync()).NativeApp;

        Assert.NotNull(holder.Router!.Get("/late", () => "late"));
        Assert.NotNull(holder.Registration!.AddEndpointFilter(async (context, next) => await next(context)));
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

        await using var app1 = (await first.BuildAsync()).NativeApp;
        await using var app2 = (await second.BuildAsync()).NativeApp;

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

        await using var app = (await builder.BuildAsync()).NativeApp;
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

        await using var app = (await builder.BuildAsync()).NativeApp;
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
            var group = routes.Group("/group");
            group.AddEndpointFilter(async (context, next) =>
            {
                var state = context.HttpContext.RequestServices.GetRequiredService<TraceState>();
                state.Events.AddRange(["outer", "in"]);
                var result = await next(context);
                state.Events.AddRange(["outer", "out"]);
                context.HttpContext.Response.Headers["X-Trace"] = string.Join(",", state.Events);
                context.HttpContext.Response.Headers["X-Scope"] = state.Id.ToString();

                return result;
            });
            group.MapGet("/sibling", (TraceState state) =>
            {
                state.Events.Add("handler");

                return Results.NoContent();
            });
            var inner = group.MapGroup("/inner");
            inner.AddEndpointFilter(async (context, next) =>
            {
                var state = context.HttpContext.RequestServices.GetRequiredService<TraceState>();
                state.Events.AddRange(["inner", "in"]);
                var result = await next(context);
                state.Events.AddRange(["inner", "out"]);

                return result;
            });
            inner.AddEndpointFilter(async (context, next) =>
            {
                var state = context.HttpContext.RequestServices.GetRequiredService<TraceState>();
                state.Events.AddRange(["local", "in"]);
                var result = await next(context);
                state.Events.AddRange(["local", "out"]);

                return result;
            });
            inner.MapGet("/delegate", (TraceState state) =>
            {
                state.Events.Add("handler");

                return Results.NoContent();
            }).WithName("delegate");
            inner.MapGet("/mvc", (TraceState state) =>
            {
                state.Events.Add("handler");

                return Results.NoContent();
            }).WithName("mvc");
        }
    }

    public sealed class FailureRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/short", (Func<string>)(() => throw new InvalidOperationException("Handler ran.")))
                .WithMiddleware<ShortCircuitMiddleware>();
            routes.Get("/missing", ([FromServices] MissingMiddleware missing) => "missing");
            routes.Get("/middleware-error", () => "error")
                .WithMiddleware<ThrowMiddleware>();
            routes.Get("/controller-error", (Func<string>)(() => throw new InvalidOperationException("controller")));
            routes.Get("/cancel", (Func<string>)(() => throw new OperationCanceledException()));
            routes.Get("/wait", async (HttpContext context, [FromServices] CancellationProbe probe) =>
            {
                probe.Started.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
            }).WithMiddleware<ObserveCancellationMiddleware>();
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

    public sealed class FourthMiddleware(TraceState state) : IMiddleware
    {
        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            state.Events.AddRange(["fourth", "in"]);
            await next(context);
            state.Events.AddRange(["fourth", "out"]);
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

    public sealed class ConventionalMiddleware(RequestDelegate next)
    {
        public Task InvokeAsync(HttpContext context)
        {
            context.Response.Headers["X-Conventional"] = "applied";

            return next(context);
        }
    }

    public sealed class MissingMiddleware : IMiddleware
    {
        public Task InvokeAsync(HttpContext context, RequestDelegate next)
            => next(context);
    }

    public sealed class ThrowMiddleware : IMiddleware
    {
        public Task InvokeAsync(HttpContext context, RequestDelegate next)
            => throw new InvalidOperationException("middleware");
    }

    public sealed class CancelMiddleware : IMiddleware
    {
        public Task InvokeAsync(HttpContext context, RequestDelegate next)
            => next(context);
    }
}

public sealed class MiddlewareController(RouteMiddlewareTests.TraceState state)
{
    public IResult Show()
    {
        state.Events.Add("handler");

        return Results.NoContent();
    }

    public IResult Fail()
        => throw new InvalidOperationException("controller");
}

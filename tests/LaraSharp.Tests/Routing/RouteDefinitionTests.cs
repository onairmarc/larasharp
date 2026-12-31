using System.Net;
using LaraSharp.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests;

public class RouteDefinitionTests
{
    [Fact]
    public async Task Build_PrefixesAndDirectRegistrations_PreserveOrderAndMounts()
    {
        var calls = new List<string>();
        var builder = Application.Configure([]).WithRoutes<MountDefinition>("/tenant/{tenant}");
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddSingleton(calls);
        builder.NativeBuilder.Services.AddSingleton<IRouteDefinition, MountDefinition>();
        builder.NativeBuilder.Services.AddTransient<IRouteDefinition>(_ => new OtherMountDefinition(calls, "factory"));
        builder.NativeBuilder.Services.AddSingleton<IRouteDefinition>(new OtherMountDefinition(calls, "instance"));
        builder.WithRoutes<LastMountDefinition>("/last");

        await using var app = await builder.BuildAsync();
        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.NativeApp.GetTestClient();

        Assert.Equal(["mount", "mount", "factory", "instance", "last"], calls);
        Assert.Equal("acme", await client.GetStringAsync("/tenant/acme/nested/value", TestContext.Current.CancellationToken));
        Assert.Equal("root", await client.GetStringAsync("/nested/value", TestContext.Current.CancellationToken));
        Assert.Equal("last", await client.GetStringAsync("/last/end", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void WithRoutes_NullPrefix_LeavesRegistrationsUnchanged()
    {
        var builder = Application.Configure([]);
        var count = builder.NativeBuilder.Services.Count;

        Assert.Throws<ArgumentNullException>(() => builder.WithRoutes<MountDefinition>(null!));
        Assert.Equal(count, builder.NativeBuilder.Services.Count);
    }

    [Fact]
    public async Task WithRoutes_DuplicatePrefix_DoesNotChangeOriginalMount()
    {
        var builder = Application.Configure([]).WithRoutes<LastMountDefinition>("/first");
        Assert.Throws<InvalidOperationException>(() => builder.WithRoutes<LastMountDefinition>("/second"));
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddSingleton<List<string>>();

        await using var app = await builder.BuildAsync();
        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.NativeApp.GetTestClient();

        Assert.Equal("last", await client.GetStringAsync("/first/end", TestContext.Current.CancellationToken));

        using var response = await client.GetAsync("/second/end", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Build_MalformedPrefix_DisposesHost()
    {
        var probe = new DisposalProbe();
        var builder = Application.Configure([]).WithRoutes<DisposalDefinition>("/{");
        builder.NativeBuilder.Services.AddSingleton(_ => probe);

        await Assert.ThrowsAnyAsync<Exception>(builder.BuildAsync);
        Assert.True(probe.Disposed);
    }

    [Fact]
    public void WithRoutes_DuplicateType_ThrowsWithoutChangingDescriptor()
    {
        var builder = Application.Configure([]).WithRoutes<FirstDefinition>();
        var services = builder.NativeBuilder.Services;
        var original = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IRouteDefinition));

        var error = Assert.Throws<InvalidOperationException>(() => builder.WithRoutes<FirstDefinition>());

        Assert.Contains(typeof(FirstDefinition).FullName!, error.Message);
        Assert.Same(original, Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IRouteDefinition)));
        Assert.Equal(ServiceLifetime.Singleton, original.Lifetime);
        Assert.Equal(typeof(FirstDefinition), original.ImplementationType);
    }

    [Fact]
    public async Task Build_DistinctDefinitions_MapsInRegistrationOrder()
    {
        var builder = Application.Configure([]).WithRoutes<FirstDefinition>().WithRoutes<SecondDefinition>();
        builder.NativeBuilder.Services.AddSingleton<List<string>>();

        await using var app = (await builder.BuildAsync()).NativeApp;

        Assert.Equal(["first", "second"], app.Services.GetRequiredService<List<string>>());
    }

    [Fact]
    public async Task Build_OneDefinition_MapsIt()
    {
        var builder = Application.Configure([]).WithRoutes<FirstDefinition>();
        builder.NativeBuilder.Services.AddSingleton<List<string>>();

        await using var app = (await builder.BuildAsync()).NativeApp;

        Assert.Equal(["first"], app.Services.GetRequiredService<List<string>>());
    }

    [Fact]
    public async Task Build_MappingThrows_PropagatesOriginalException()
    {
        var builder = Application.Configure([]).WithRoutes<ThrowingDefinition>();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(builder.BuildAsync);

        Assert.Same(ThrowingDefinition.Error, error);
    }

    [Fact]
    public async Task Build_MappingThrows_DisposesHostServices()
    {
        var probe = new DisposalProbe();
        var builder = Application.Configure([]).WithRoutes<DisposalDefinition>();
        builder.NativeBuilder.Services.AddSingleton(_ => probe);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(builder.BuildAsync);

        Assert.Same(ThrowingDefinition.Error, error);
        Assert.True(probe.Disposed);
    }

    [Fact]
    public async Task Build_MappingAndDisposalThrow_PreservesBothErrors()
    {
        var probe = new DisposalProbe { Error = new InvalidOperationException("disposal failed") };
        var builder = Application.Configure([]).WithRoutes<DisposalDefinition>();
        builder.NativeBuilder.Services.AddSingleton(_ => probe);

        var error = await Assert.ThrowsAsync<AggregateException>(builder.BuildAsync);

        Assert.Equal(2, error.InnerExceptions.Count);
        Assert.Same(ThrowingDefinition.Error, error.InnerExceptions[0]);
        Assert.Same(probe.Error, error.InnerExceptions[1]);
        Assert.True(probe.Disposed);
    }

    [Fact]
    public async Task Build_DependencyResolutionFails_PropagatesException()
    {
        var builder = Application.Configure([]).WithRoutes<FirstDefinition>();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(builder.BuildAsync);

        Assert.Contains(typeof(List<string>).ToString(), error.Message);
    }

    [Fact]
    public async Task Build_NativeEndpoint_UsesMiddlewareMetadataAndScopedService()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<MessageService>();

        await using var app = (await builder.BuildAsync()).NativeApp;
        app.MapGroup("/api")
            .MapGet("/message", (MessageService service) => service.Message)
            .WithName("message")
            .WithMetadata(new TestMetadata("native metadata"));
        app.Use(async (context, next) =>
        {
            context.Response.Headers.Append("X-Test-Middleware", "executed");
            await next(context);
        });
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

        using var response = await client.GetAsync("/api/message", TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
        Assert.Equal("scoped response", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("executed", Assert.Single(response.Headers.GetValues("X-Test-Middleware")));
        var endpoint = Assert.Single(((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints));
        Assert.Equal("message", endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName);
        Assert.Equal("native metadata", endpoint.Metadata.GetMetadata<TestMetadata>()?.Value);
    }

    [Fact]
    public async Task Build_HelperMappedHandler_UsesRequestScopedService()
    {
        var builder = Application.Configure([]).WithRoutes<HelperDefinition>();
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<ScopedIdentity>();

        await using var app = (await builder.BuildAsync()).NativeApp;
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();

        var first = await client.GetStringAsync("/helper", TestContext.Current.CancellationToken);
        var second = await client.GetStringAsync("/helper", TestContext.Current.CancellationToken);

        var firstParts = first.Split(':');
        Assert.Equal(2, firstParts.Length);
        Assert.Equal(firstParts[0], firstParts[1]);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task Build_DirectNativeHandler_MissingServiceThrows()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = (await builder.BuildAsync()).NativeApp;
        app.MapGet("/missing-service", ([FromServices] ScopedIdentity identity) => identity.Id.ToString());

        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("/missing-service", TestContext.Current.CancellationToken));

        Assert.Contains(nameof(ScopedIdentity), error.Message);
    }

    [Fact]
    public async Task Build_WrapperHandler_MissingServiceThrows()
    {
        var builder = Application.Configure([]).WithRoutes<MissingServiceDefinition>();
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = (await builder.BuildAsync()).NativeApp;
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("/missing-service", TestContext.Current.CancellationToken));
        Assert.Contains(nameof(ScopedIdentity), error.Message);
    }

    [Theory]
    [InlineData("GET", "/item")]
    [InlineData("HEAD", "/item")]
    [InlineData("POST", "/item")]
    [InlineData("GET", "/absent")]
    public async Task Wrapper_MethodMatching_MatchesNative(string method, string path)
    {
        var builder = Application.Configure([]).WithRoutes<ParityDefinition>();
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = (await builder.BuildAsync()).NativeApp;
        app.MapGet("/native/item", () => "value");

        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

        using var wrapperRequest = new HttpRequestMessage(new HttpMethod(method), "/wrapper" + path);
        using var nativeRequest = new HttpRequestMessage(new HttpMethod(method), "/native" + path);
        using var wrapper = await client.SendAsync(wrapperRequest, TestContext.Current.CancellationToken);
        using var native = await client.SendAsync(nativeRequest, TestContext.Current.CancellationToken);
        Assert.Equal(native.StatusCode, wrapper.StatusCode);
        Assert.Equal(native.Content.Headers.Allow, wrapper.Content.Headers.Allow);
    }

    [Theory]
    [InlineData("api.example.com", "GET", HttpStatusCode.OK, "")]
    [InlineData("other.example.com", "GET", HttpStatusCode.NotFound, "")]
    [InlineData("api.example.com", "POST", HttpStatusCode.MethodNotAllowed, "GET")]
    public async Task Build_NativeHostConstraint_UsesNativeMatching(string host, string method, HttpStatusCode status, string allow)
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();
        await using var app = (await builder.BuildAsync()).NativeApp;
        app.MapGroup("/native").MapGet("/host", () => "native").RequireHost("api.example.com");
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), "/native/host");
        request.Headers.Host = host;

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(allow, string.Join(", ", response.Content.Headers.Allow));
    }

    public sealed class MountDefinition(List<string> calls) : IRouteDefinition
    {
        public void Map(Router routes)
        {
            calls.Add("mount");
            routes.Prefix("/nested").Group(group => group.Get("/value", (HttpContext context) =>
                context.Request.RouteValues["tenant"]?.ToString() ?? "root"));
        }
    }

    public sealed class OtherMountDefinition(List<string> calls, string name) : IRouteDefinition
    {
        public void Map(Router routes)
            => calls.Add(name);
    }

    public sealed class LastMountDefinition(List<string> calls) : IRouteDefinition
    {
        public void Map(Router routes)
        {
            calls.Add("last");
            routes.Get("/end", () => "last");
        }
    }

    public sealed class FirstDefinition(List<string> calls) : IRouteDefinition
    {
        public void Map(Router routes)
            => calls.Add("first");
    }

    public sealed class SecondDefinition(List<string> calls) : IRouteDefinition
    {
        public void Map(Router routes)
            => calls.Add("second");
    }

    public sealed class ThrowingDefinition : IRouteDefinition
    {
        public static InvalidOperationException Error { get; } = new("mapping failed");

        public void Map(Router routes)
            => throw Error;
    }

    public sealed class DisposalDefinition(DisposalProbe probe) : IRouteDefinition
    {
        public void Map(Router routes)
        {
            GC.KeepAlive(probe);

            throw ThrowingDefinition.Error;
        }
    }

    public sealed class DisposalProbe : IDisposable
    {
        public bool Disposed { get; private set; }
        public Exception? Error { get; init; }

        public void Dispose()
        {
            Disposed = true;

            if (Error is not null)
            {
                throw Error;
            }
        }
    }

    public sealed class HelperDefinition : IRouteDefinition
    {
        public void Map(Router routes)
            => ExternalRouteHelper.Map(routes);
    }

    public sealed class ParityDefinition : IRouteDefinition
    {
        public void Map(Router routes)
            => routes.Get("/wrapper/item", () => "value");
    }

    public sealed class MissingServiceDefinition : IRouteDefinition
    {
        public void Map(Router routes)
            => routes.Get("/missing-service", ([FromServices] ScopedIdentity identity) => identity.Id.ToString());
    }

    public sealed class ScopedIdentity
    {
        public Guid Id { get; } = Guid.NewGuid();
    }

    public sealed class MessageService
    {
        public string Message
            => "scoped response";
    }

    public sealed record TestMetadata(string Value);
}

internal static class ExternalRouteHelper
{
    internal static void Map(Router routes)
        => routes.Get("/helper", (RouteDefinitionTests.ScopedIdentity first, HttpContext context) =>
            $"{first.Id}:{context.RequestServices.GetRequiredService<RouteDefinitionTests.ScopedIdentity>().Id}");
}
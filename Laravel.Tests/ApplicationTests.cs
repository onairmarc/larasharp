using Laravel.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class ApplicationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Application_Dispose_DisposesNativeHost(bool asynchronous)
    {
        var tracker = new DisposalTracker();
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton(_ => tracker);
        var app = builder.Build();
        _ = app.NativeApp.Services.GetRequiredService<DisposalTracker>();

        if (asynchronous)
            await app.DisposeAsync();
        else
            app.Dispose();

        Assert.True(tracker.Disposed);
    }

    [Fact]
    public async Task Configure_CommandLineArguments_PassesThemToNativeConfiguration()
    {
        var builder = Application.Configure(["--example=value"]);
        await using var app = builder.Build().NativeApp;

        Assert.Equal("value", app.Configuration["example"]);
    }

    [Fact]
    public async Task Build_RouteClasses_MapsInOrderAndServesRequests()
    {
        var builder = Application.Configure([])
            .WithRoutes<WebRoutes>()
            .WithRoutes<ApiRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddSingleton<List<string>>();

        await using var app = builder.Build().NativeApp;
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

        Assert.Equal(["web", "api"], app.Services.GetRequiredService<List<string>>());
        Assert.Equal("web", await client.GetStringAsync("/", TestContext.Current.CancellationToken));
        Assert.Equal("api", await client.GetStringAsync("/api", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void WithRoutes_DuplicateClass_ThrowsWithoutAddingRegistration()
    {
        var builder = Application.Configure([]).WithRoutes<WebRoutes>();
        var count = builder.NativeBuilder.Services.Count;

        var error = Assert.Throws<InvalidOperationException>(() => builder.WithRoutes<WebRoutes>());

        Assert.Contains(typeof(WebRoutes).FullName!, error.Message);
        Assert.Equal(count, builder.NativeBuilder.Services.Count);
    }

    [Fact]
    public void Build_RouteMappingFails_DisposesHostAndPropagatesOriginalError()
    {
        var tracker = new DisposalTracker();
        var builder = Application.Configure([]).WithRoutes<FailingRoutes>("/prefix");
        builder.NativeBuilder.Services.AddSingleton(_ => tracker);

        var error = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.Same(FailingRoutes.Error, error);
        Assert.True(tracker.Disposed);
    }

    [Fact]
    public void Build_MappingAndDisposalFail_ReportsBothErrors()
    {
        var builder = Application.Configure([]).WithRoutes<FailingRoutes>("/prefix");
        builder.NativeBuilder.Services.AddSingleton<DisposalTracker>(_ => new ThrowingDisposalTracker());

        var error = Assert.Throws<AggregateException>(() => builder.Build());

        Assert.Same(FailingRoutes.Error, error.InnerExceptions[0]);
        Assert.Same(ThrowingDisposalTracker.Error, error.InnerExceptions[1]);
    }

    [Fact]
    public void Build_LaterDefinitionResolutionFails_DisposesHost()
    {
        var tracker = new DisposalTracker();
        var builder = Application.Configure([]).WithRoutes<FailingRoutes>().WithRoutes<UnresolvableRoutes>();
        builder.NativeBuilder.Services.AddSingleton(_ => tracker);
        builder.NativeBuilder.Services.AddSingleton<MessageDependency>(_ => throw new InvalidOperationException("dependency failed"));

        var error = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.Equal("dependency failed", error.Message);
        Assert.True(tracker.Disposed);
    }

    public sealed class WebRoutes(List<string> calls) : IRouteDefinition
    {
        public void Map(Router routes)
        {
            calls.Add("web");
            routes.Get("/", () => "web");
        }
    }

    public sealed class ApiRoutes(List<string> calls) : IRouteDefinition
    {
        public void Map(Router routes)
        {
            calls.Add("api");
            routes.Get("/api", () => "api");
        }
    }

    public sealed class FailingRoutes(DisposalTracker tracker) : IRouteDefinition
    {
        public static InvalidOperationException Error { get; } = new("route mapping failed");

        public void Map(Router routes)
        {
            _ = tracker;
            routes.Group(group => throw Error);
        }
    }

    public sealed class MessageDependency;

    public sealed class UnresolvableRoutes(MessageDependency dependency) : IRouteDefinition
    {
        public void Map(Router routes) => _ = dependency;
    }

    public class DisposalTracker : IDisposable
    {
        public bool Disposed { get; private set; }

        public virtual void Dispose() => Disposed = true;
    }

    public sealed class ThrowingDisposalTracker : DisposalTracker
    {
        public static InvalidOperationException Error { get; } = new("disposal failed");

        public override void Dispose() => throw Error;
    }
}

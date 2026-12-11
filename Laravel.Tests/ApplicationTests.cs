using Laravel.Foundation;
using Laravel.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class ApplicationTests
{
    [Fact]
    public async Task Configure_Options_ApplyHostSettings()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var webRoot = Path.Combine(directory.FullName, "wwwroot");
            Directory.CreateDirectory(webRoot);
            var builder = Application.Configure(new ApplicationOptions([])
            {
                ApplicationName = "TestApplication",
                EnvironmentName = "TestEnvironment",
                ContentRootPath = directory.FullName,
                WebRootPath = webRoot,
            });

            Assert.Equal("TestApplication", builder.NativeBuilder.Environment.ApplicationName);
            Assert.Equal("TestEnvironment", builder.NativeBuilder.Environment.EnvironmentName);
            Assert.Equal(Path.GetFullPath(directory.FullName), builder.NativeBuilder.Environment.ContentRootPath);
            Assert.Equal(Path.GetFullPath(webRoot), builder.NativeBuilder.Environment.WebRootPath);
            await using var app = await builder.BuildAsync();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task Configure_OptionsArguments_ReachNativeConfiguration()
    {
        var args = new[] { "--example=value" };
        var options = new ApplicationOptions(args);
        args[0] = "--example=changed";
        await using var app = await Application.Configure(options).BuildAsync();

        Assert.Equal("--example=value", options.Args[0]);
        Assert.False(options.Args is string[]);
        var collection = Assert.IsAssignableFrom<IList<string>>(options.Args);
        Assert.Throws<NotSupportedException>(() => collection[0] = "--example=changed");
        Assert.Equal("value", app.NativeApp.Configuration["example"]);
    }

    [Fact]
    public void Run_NullInputs_ThrowBeforeConfiguringHost()
    {
        var configured = false;
        Assert.Throws<ArgumentNullException>(() => { _ = Application.RunAsync((string[])null!, _ => configured = true); });
        Assert.Throws<ArgumentNullException>(() => { _ = Application.RunAsync((ApplicationOptions)null!, _ => configured = true); });
        Assert.Throws<ArgumentNullException>(() => { _ = Application.RunAsync(Array.Empty<string>(), null!); });
        Assert.Throws<ArgumentNullException>(() => { _ = Application.RunAsync(new ApplicationOptions([]), null!); });
        Assert.False(configured);
    }

    [Fact]
    public void ApplicationOptions_NullArguments_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new ApplicationOptions(null!));

    [Fact]
    public void Configure_NullOptions_Throws() =>
        Assert.Throws<ArgumentNullException>(() => Application.Configure((ApplicationOptions)null!));

    [Fact]
    public async Task Configure_NullArguments_UsesEmptyArguments()
    {
        await using var app = await Application.Configure((string[])null!).BuildAsync();
        Assert.NotNull(app.NativeApp);
    }

    [Fact]
    public async Task Application_DisposeAsync_DisposesNativeHost()
    {
        var tracker = new DisposalTracker();
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton(_ => tracker);

        var app = await builder.BuildAsync();
        _ = app.NativeApp.Services.GetRequiredService<DisposalTracker>();

        await app.DisposeAsync();

        Assert.True(tracker.Disposed);
    }

    [Fact]
    public async Task Configure_CommandLineArguments_PassesThemToNativeConfiguration()
    {
        var builder = Application.Configure(["--example=value"]);
        await using var app = (await builder.BuildAsync()).NativeApp;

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

        await using var app = (await builder.BuildAsync()).NativeApp;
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
    public async Task Build_RouteMappingFails_DisposesHostAndPropagatesOriginalError()
    {
        var tracker = new DisposalTracker();
        var builder = Application.Configure([]).WithRoutes<FailingRoutes>("/prefix");
        builder.NativeBuilder.Services.AddSingleton(_ => tracker);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(builder.BuildAsync);

        Assert.Same(FailingRoutes.Error, error);
        Assert.True(tracker.Disposed);
    }

    [Fact]
    public async Task Build_MappingAndDisposalFail_ReportsBothErrors()
    {
        var builder = Application.Configure([]).WithRoutes<FailingRoutes>("/prefix");
        builder.NativeBuilder.Services.AddSingleton<DisposalTracker>(_ => new ThrowingDisposalTracker());

        var error = await Assert.ThrowsAsync<AggregateException>(builder.BuildAsync);

        Assert.Same(FailingRoutes.Error, error.InnerExceptions[0]);
        Assert.Same(ThrowingDisposalTracker.Error, error.InnerExceptions[1]);
    }

    [Fact]
    public async Task Build_RouteMappingFails_WaitsForAsyncDisposal()
    {
        var tracker = new ServiceProviderTests.ControlledDisposalTracker();
        var builder = Application.Configure([]).WithRoutes<FailingRoutes>();
        builder.NativeBuilder.Services.AddSingleton<DisposalTracker>(_ => tracker);

        var build = builder.BuildAsync();
        try
        {
            await tracker.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.False(build.IsCompleted);
        }
        finally
        {
            tracker.Release.TrySetResult();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => build);
        Assert.Same(FailingRoutes.Error, error);
        Assert.True(tracker.Disposed);
    }

    [Fact]
    public async Task Build_LaterDefinitionResolutionFails_DisposesHost()
    {
        var tracker = new DisposalTracker();
        var builder = Application.Configure([]).WithRoutes<FailingRoutes>().WithRoutes<UnresolvableRoutes>();
        builder.NativeBuilder.Services.AddSingleton(_ => tracker);
        builder.NativeBuilder.Services.AddSingleton<MessageDependency>(_ => throw new InvalidOperationException("dependency failed"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(builder.BuildAsync);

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

    public class DisposalTracker : IAsyncDisposable
    {
        public bool Disposed { get; private set; }

        public virtual async ValueTask DisposeAsync()
        {
            await Task.Yield();
            Disposed = true;
        }
    }

    public sealed class ThrowingDisposalTracker : DisposalTracker
    {
        public static InvalidOperationException Error { get; } = new("disposal failed");

        public override async ValueTask DisposeAsync()
        {
            await Task.Yield();
            throw Error;
        }
    }
}

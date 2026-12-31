using LaraSharp.ExampleApp.Providers;
using LaraSharp.ExampleApp.Services;
using LaraSharp.Foundation;
using LaraSharp.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ServiceProvider = LaraSharp.Foundation.ServiceProvider;

namespace LaraSharp.Tests;

public class ServiceProviderTests
{
    [Fact]
    public async Task WithProvider_PackageAndApplication_PreserveNativeOverrideAndOrder()
    {
        var builder = Application.Configure([]).WithProvider<ExampleServiceProvider>().WithProvider<OverrideProvider>();
        await using var app = await builder.BuildAsync();

        var greetings = app.NativeApp.Services.GetServices<ExampleGreeting>().ToArray();
        Assert.Equal(2, greetings.Length);
        Assert.Same(greetings[1], app.NativeApp.Services.GetRequiredService<ExampleGreeting>());
    }

    [Fact]
    public async Task Build_IndependentBuilders_OnlySelectExplicitProviders()
    {
        var selected = Application.Configure([]).WithProvider<ExampleServiceProvider>();
        var unselected = Application.Configure([]);

        await using var first = await selected.BuildAsync();
        await using var second = await unselected.BuildAsync();

        Assert.NotNull(first.NativeApp.Services.GetService<ExampleGreeting>());
        Assert.Null(second.NativeApp.Services.GetService<ExampleGreeting>());

        await using var third = await Application.Configure([]).WithProvider<ExampleServiceProvider>().BuildAsync();
        Assert.NotSame(first.NativeApp.Services.GetRequiredService<ExampleGreeting>(), third.NativeApp.Services.GetRequiredService<ExampleGreeting>());
    }

    [Fact]
    public async Task WithProvider_DuplicateAndDisposable_RejectWithoutChangingServices()
    {
        var builder = Application.Configure([]).WithProvider<ExampleServiceProvider>();
        var count = builder.NativeBuilder.Services.Count;

        Assert.Throws<InvalidOperationException>(() => builder.WithProvider<ExampleServiceProvider>());
        Assert.Contains("disposable", Assert.Throws<InvalidOperationException>(() => builder.WithProvider<DisposableProvider>()).Message);
        Assert.Contains("disposable", Assert.Throws<InvalidOperationException>(() => builder.WithProvider<AsyncDisposableProvider>()).Message);
        Assert.Equal(count, builder.NativeBuilder.Services.Count);

        await using var app = await builder.BuildAsync();
        Assert.NotNull(app.NativeApp.Services.GetRequiredService<ExampleGreeting>());
    }

    [Fact]
    public async Task Build_NestedProviders_BootInCallEntryOrderBeforeMapping()
    {
        var calls = new List<string>();
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton(calls);
        builder.WithProvider<OuterProvider>().WithRoutes<RecordingRoutes>();

        await using var app = await builder.BuildAsync();

        Assert.Equal(["outer register", "inner register", "outer boot", "inner boot", "map"], calls);
        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = builder.BuildAsync();
        });
        Assert.Throws<InvalidOperationException>(() => builder.WithProvider<ExampleServiceProvider>());
    }

    [Fact]
    public async Task WithProvider_RecursiveDuplicateCaught_BuilderRemainsUsable()
    {
        var builder = Application.Configure([]).WithProvider<CaughtDuplicateProvider>();
        await using var app = await builder.BuildAsync();
    }

    [Fact]
    public void WithProvider_RecursiveDuplicateEscapes_PoisonsBuilder()
    {
        var builder = Application.Configure([]);

        var error = Assert.Throws<InvalidOperationException>(() => builder.WithProvider<RecursiveProvider>());
        Assert.Contains(nameof(RecursiveProvider), error.Message);
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = builder.BuildAsync();
        });
        Assert.Throws<InvalidOperationException>(() => builder.WithProvider<ExampleServiceProvider>());
    }

    [Fact]
    public void WithProvider_CaughtNestedFailure_StillPoisonsOuterRegistration()
    {
        var builder = Application.Configure([]);

        var error = Assert.Throws<InvalidOperationException>(() => builder.WithProvider<CaughtFailureProvider>());
        Assert.NotNull(error.InnerException);
        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = builder.BuildAsync();
        });
    }

    [Fact]
    public void WithProvider_CaughtNestedRegistrationFailure_PreservesCause()
    {
        var builder = Application.Configure([]);

        var error = Assert.Throws<InvalidOperationException>(() => builder.WithProvider<CaughtRegistrationFailureProvider>());
        Assert.Same(FailingRegistrationProvider.Error, error.InnerException?.InnerException);
        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = builder.BuildAsync();
        });
    }

    [Fact]
    public void WithProvider_ConstructorFails_PreservesFailureAndPoisonsBuilder()
    {
        var builder = Application.Configure([]);

        var error = Assert.Throws<InvalidOperationException>(() => builder.WithProvider<FailingConstructorProvider>());
        Assert.Contains("construction", error.Message);
        Assert.Same(FailingConstructorProvider.Error, error.InnerException);
        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = builder.BuildAsync();
        });
    }

    [Fact]
    public async Task WithProvider_RegistrationFails_RetryWithFreshBuilderSucceeds()
    {
        var builder = Application.Configure([]);

        var error = Assert.Throws<InvalidOperationException>(() => builder.WithProvider<FailingRegistrationProvider>());
        Assert.Contains("registration", error.Message);
        Assert.Same(FailingRegistrationProvider.Error, error.InnerException);
        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = builder.BuildAsync();
        });

        await using var retry = await Application.Configure([]).WithProvider<ExampleServiceProvider>().BuildAsync();
        Assert.NotNull(retry.NativeApp.Services.GetService<ExampleGreeting>());
    }

    [Fact]
    public async Task Build_BootFails_DisposesHostAndDoesNotMap()
    {
        var tracker = new ApplicationTests.DisposalTracker();
        var calls = new List<string>();
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton(_ => tracker);
        builder.NativeBuilder.Services.AddSingleton(calls);
        builder.WithProvider<FailingBootProvider>().WithProvider<InnerProvider>().WithRoutes<RecordingRoutes>();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(builder.BuildAsync);
        Assert.Contains("boot", error.Message);
        Assert.Same(FailingBootProvider.Error, error.InnerException);
        Assert.True(tracker.Disposed);
        Assert.Equal(["inner register"], calls);
    }

    [Fact]
    public async Task Build_BootAndDisposalFail_ReportsBoth()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton<ApplicationTests.DisposalTracker>(_ => new ApplicationTests.ThrowingDisposalTracker());
        builder.WithProvider<FailingBootProvider>();

        var error = await Assert.ThrowsAsync<AggregateException>(builder.BuildAsync);
        Assert.Same(FailingBootProvider.Error, error.InnerExceptions[0].InnerException);
        Assert.Same(ApplicationTests.ThrowingDisposalTracker.Error, error.InnerExceptions[1]);
    }

    [Fact]
    public async Task Build_CleanupPending_RejectsFurtherBuildAndProviderRegistration()
    {
        var tracker = new ControlledDisposalTracker();
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton<ApplicationTests.DisposalTracker>(_ => tracker);
        builder.WithProvider<FailingBootProvider>();

        var build = builder.BuildAsync();

        try
        {
            await tracker.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.False(build.IsCompleted);
            Assert.Throws<InvalidOperationException>(() =>
            {
                _ = builder.BuildAsync();
            });
            Assert.Throws<InvalidOperationException>(() => builder.WithProvider<ExampleServiceProvider>());
        }
        finally
        {
            tracker.Release.TrySetResult();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => build);
        Assert.Same(FailingBootProvider.Error, error.InnerException);
        Assert.True(tracker.Disposed);
    }

    public sealed class ControlledDisposalTracker : ApplicationTests.DisposalTracker
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask DisposeAsync()
        {
            Started.TrySetResult();
            await Release.Task;
            await base.DisposeAsync();
        }
    }

    public sealed class DisposableProvider : ServiceProvider, IDisposable
    {
        public DisposableProvider()
        {
            throw new InvalidOperationException("must not construct");
        }
        public void Dispose()
        {
        }
    }

    public sealed class AsyncDisposableProvider : ServiceProvider, IAsyncDisposable
    {
        public AsyncDisposableProvider()
        {
            throw new InvalidOperationException("must not construct");
        }
        public ValueTask DisposeAsync()
            => ValueTask.CompletedTask;
    }

    public sealed class OverrideProvider : ServiceProvider
    {
        public override void Register(ApplicationBuilder builder)
            => builder.NativeBuilder.Services.AddSingleton<ExampleGreeting>();
    }

    public sealed class FailingRegistrationProvider : ServiceProvider
    {
        public static InvalidOperationException Error { get; } = new("registration");
        public override void Register(ApplicationBuilder builder)
            => throw Error;
    }

    public sealed class OuterProvider : ServiceProvider
    {
        public override void Register(ApplicationBuilder builder)
        {
            ((List<string>)builder.NativeBuilder.Services.First(x => x.ServiceType == typeof(List<string>)).ImplementationInstance!).Add("outer register");
            builder.WithProvider<InnerProvider>();
            Assert.Throws<InvalidOperationException>(() =>
            {
                _ = builder.BuildAsync();
            });
        }

        public override void Boot(Application app)
            => app.NativeApp.Services.GetRequiredService<List<string>>().Add("outer boot");
    }

    public sealed class InnerProvider : ServiceProvider
    {
        public override void Register(ApplicationBuilder builder)
            => ((List<string>)builder.NativeBuilder.Services.First(x => x.ServiceType == typeof(List<string>)).ImplementationInstance!).Add("inner register");
        public override void Boot(Application app)
            => app.NativeApp.Services.GetRequiredService<List<string>>().Add("inner boot");
    }

    public sealed class RecordingRoutes(List<string> calls) : IRouteDefinition
    {
        public void Map(Router routes)
            => calls.Add("map");
    }

    public sealed class CaughtDuplicateProvider : ServiceProvider
    {
        public override void Register(ApplicationBuilder builder)
            => Assert.Throws<InvalidOperationException>(() => builder.WithProvider<CaughtDuplicateProvider>());
    }

    public sealed class RecursiveProvider : ServiceProvider
    {
        public override void Register(ApplicationBuilder builder)
            => builder.WithProvider<RecursiveProvider>();
    }

    public sealed class FailingConstructorProvider : ServiceProvider
    {
        public FailingConstructorProvider()
        {
            throw Error;
        }
        public static InvalidOperationException Error { get; } = new("constructor");
    }

    public sealed class CaughtFailureProvider : ServiceProvider
    {
        public override void Register(ApplicationBuilder builder)
            => Assert.Throws<InvalidOperationException>(() => builder.WithProvider<FailingConstructorProvider>());
    }

    public sealed class CaughtRegistrationFailureProvider : ServiceProvider
    {
        public override void Register(ApplicationBuilder builder)
            => Assert.Throws<InvalidOperationException>(() => builder.WithProvider<FailingRegistrationProvider>());
    }

    public sealed class FailingBootProvider : ServiceProvider
    {
        public static InvalidOperationException Error { get; } = new("boot");
        public override void Boot(Application app)
        {
            _ = app.NativeApp.Services.GetRequiredService<ApplicationTests.DisposalTracker>();

            throw Error;
        }
    }
}

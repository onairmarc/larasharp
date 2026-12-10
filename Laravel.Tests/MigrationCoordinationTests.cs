using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace Laravel.Tests;

public class MigrationCoordinationTests
{
    private static readonly MigrationLockOptions Options = new("app:migrations", TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1));

    [Fact]
    public async Task ConcurrentRuns_KeepLeaseWhileMigrationScopeDisposes()
    {
        var disposing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new TestProvider();
        var disposals = 0;
        await using var app = await Build(provider, () => { }, onDispose: () =>
        {
            if (Interlocked.Increment(ref disposals) == 1)
            {
                disposing.SetResult();
                release.Task.GetAwaiter().GetResult();
            }
        });
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();
        var first = Task.Run(() => coordinator.MigrateUpAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await disposing.Task.WaitAsync(TestContext.Current.CancellationToken);
        var second = Task.Run(() => coordinator.MigrateUpAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await provider.SecondAttempt.Task.WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, provider.Disposals);
        release.SetResult();
        await Task.WhenAll(first, second);
        Assert.Equal(2, provider.Disposals);
    }

    [Fact]
    public async Task ConcurrentRuns_HoldLeaseAcrossRunnerAndScopeDisposal()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new TestProvider();
        var calls = 0;
        Action operation = () =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.SetResult();
                release.Task.GetAwaiter().GetResult();
            }
        };
        await using var app = await Build(provider, operation);
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();
        var first = Task.Run(() => coordinator.MigrateUpAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        var second = Task.Run(() => coordinator.MigrateUpAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await provider.SecondAttempt.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, Volatile.Read(ref calls));
        release.SetResult();
        await Task.WhenAll(first, second);
        Assert.Equal(2, calls);
        Assert.Equal(2, provider.Disposals);
    }

    [Fact]
    public async Task AcquisitionFailure_DoesNotResolveRunner()
    {
        var provider = new TestProvider { AcquisitionError = new InvalidOperationException("acquire") };
        var calls = 0;
        await using var app = await Build(provider, () => calls++);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task CancellationDuringRun_IsReportedAfterRunAndLeaseDisposal()
    {
        using var cancellation = new CancellationTokenSource();
        var provider = new TestProvider();
        await using var app = await Build(provider, cancellation.Cancel);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(cancellation.Token));
        Assert.Equal(1, provider.Disposals);
    }

    [Fact]
    public async Task LossDuringRun_IsReportedAfterRunAndLeaseDisposal()
    {
        var provider = new TestProvider();
        await using var app = await Build(provider, provider.Lost.Cancel);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, provider.Disposals);
    }

    [Fact]
    public async Task LossBeforeRun_DisposesLeaseWithoutRunning()
    {
        var provider = new TestProvider();
        provider.Lost.Cancel();
        var calls = 0;
        await using var app = await Build(provider, () => calls++);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, calls);
        Assert.Equal(1, provider.Disposals);
    }

    [Fact]
    public async Task LossDuringReservation_DoesNotStartRollback()
    {
        var provider = new TestProvider();
        var calls = 0;
        await using var app = await Build(provider, () => calls++, onReservation: provider.Lost.Cancel);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().RollbackAsync(1, TestContext.Current.CancellationToken));

        Assert.Equal(0, calls);
        Assert.Equal(1, provider.Disposals);
    }

    [Theory]
    [InlineData("server=secret")]
    [InlineData("")]
    public async Task InvalidKey_FailsBeforeAcquisition(string key)
    {
        var provider = new TestProvider();
        await using var app = await Build(provider, () => { }, Options with { ResourceKey = key });
        await Assert.ThrowsAsync<ArgumentException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, provider.Attempts);
    }

    [Fact]
    public async Task OperationAndLeaseDisposalFailure_PreservesBoth()
    {
        var provider = new TestProvider { DisposalError = new InvalidOperationException("dispose") };
        await using var app = await Build(provider, () => throw new InvalidOperationException("operation"));
        var error = await Assert.ThrowsAsync<AggregateException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));
        Assert.Equal("operation", error.InnerExceptions[0].Message);
        Assert.Equal("dispose", error.InnerExceptions[1].Message);
    }

    [Fact]
    public async Task CancelledBeforeAcquisition_DoesNotRun()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var provider = new TestProvider();
        await using var app = await Build(provider, () => { });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(cancellation.Token));
        Assert.Equal(0, provider.Attempts);
    }

    [Fact]
    public async Task AcquisitionTimeout_DoesNotStartRunner()
    {
        var provider = new TestProvider();
        var held = await provider.AcquireAsync(Options.ResourceKey, Options.LeaseDuration, TestContext.Current.CancellationToken);
        var calls = 0;
        await using var app = await Build(provider, () => calls++, Options with { AcquisitionTimeout = TimeSpan.FromMilliseconds(50) });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, calls);
        await held.DisposeAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CommandAndStartup_AcquireAndDisposeLease(bool startup)
    {
        var provider = new TestProvider();
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var app = Application.ConfigureCommands(startup ? [] : ["migrate"], builder =>
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                options =>
                {
                    options.UseProvider(new SqliteMigrationProvider(), connectionString);
                    options.AddMigration<CoordinatedOwnedMigration>();
                },
                migrateOnStartup: startup);
            builder.NativeBuilder.Services.AddSingleton(new CoordinatedMigrationCallbacks(() => { }, () => { }));
            builder.NativeBuilder.Services.AddSingleton<IMigrationLockProvider>(provider);
            builder.NativeBuilder.Services.AddSingleton(Options);
            if (startup)
            {
                builder.NativeBuilder.WebHost.UseTestServer();
                builder.NativeBuilder.Services.AddHostedService<StopOnStart>();
            }
        });
        Assert.Equal(0, await app.RunAsync());
        Assert.Equal(1, provider.Attempts);
        Assert.Equal(1, provider.Disposals);
    }

    private sealed class StopOnStart(IHostApplicationLifetime lifetime) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            lifetime.ApplicationStarted.Register(lifetime.StopApplication);
            return Task.CompletedTask;
        }
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static Task<Application> Build(
        TestProvider provider, Action operation, MigrationLockOptions? options = null, Action? onReservation = null, Action? onDispose = null)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<CoordinatedOwnedMigration>();
            });
        builder.NativeBuilder.Services.AddSingleton<IMigrationLockProvider>(provider);
        builder.NativeBuilder.Services.AddSingleton(options ?? Options);
        builder.NativeBuilder.Services.AddSingleton(new CoordinatedMigrationCallbacks(operation, onDispose ?? (() => { })));
        if (onReservation is not null)
            builder.NativeBuilder.Services.AddSingleton<IMigrationParameterSyntax>(new ReservationCallbackSyntax(onReservation));
        return builder.BuildAsync();
    }

    private sealed class ReservationCallbackSyntax(Action callback) : IMigrationParameterSyntax
    {
        public string ParameterName(int index) => $"p{index}";

        public string Placeholder(int index)
        {
            if (index == 0)
                callback();
            return $"@p{index}";
        }
    }

    private sealed class TestProvider : IMigrationLockProvider
    {
        private readonly SemaphoreSlim _semaphore = new(1, 1);
        public readonly CancellationTokenSource Lost = new();
        public readonly TaskCompletionSource SecondAttempt = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Exception? AcquisitionError { get; init; }
        public Exception? DisposalError { get; init; }
        public int Attempts;
        public int Disposals;

        public async ValueTask<IMigrationLockLease> AcquireAsync(string resourceKey, TimeSpan leaseDuration, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref Attempts) == 2)
                SecondAttempt.TrySetResult();
            if (AcquisitionError is not null)
                throw AcquisitionError;
            await _semaphore.WaitAsync(cancellationToken);
            return new Lease(this);
        }

        private sealed class Lease(TestProvider owner) : IMigrationLockLease
        {
            public CancellationToken Lost => owner.Lost.Token;
            public ValueTask DisposeAsync()
            {
                Interlocked.Increment(ref owner.Disposals);
                owner._semaphore.Release();
                if (owner.DisposalError is not null)
                    throw owner.DisposalError;
                return ValueTask.CompletedTask;
            }
        }
    }
}

using System.Runtime.ExceptionServices;
using FluentMigrator.Runner;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Database;

public interface IMigrationLockProvider
{
    ValueTask<IMigrationLockLease> AcquireAsync(string resourceKey, TimeSpan leaseDuration, CancellationToken cancellationToken);
}

public interface IMigrationLockLease : IAsyncDisposable
{
    CancellationToken Lost { get; }
}

public sealed record MigrationLockOptions(string ResourceKey, TimeSpan AcquisitionTimeout, TimeSpan LeaseDuration);

public sealed class MigrationCoordinator(IServiceScopeFactory scopes, IServiceProvider services)
{
    public Task MigrateUpAsync(CancellationToken cancellationToken = default) =>
        RunAsync(runner => runner.MigrateUp(), cancellationToken);

    public Task RollbackAsync(int steps, CancellationToken cancellationToken = default) =>
        RunAsync(runner => runner.Rollback(steps), cancellationToken);

    public Task RollbackToVersionAsync(long version, CancellationToken cancellationToken = default) =>
        RunAsync(runner => runner.RollbackToVersion(version), cancellationToken);

    private async Task RunAsync(Action<IMigrationRunner> operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var provider = services.GetService<IMigrationLockProvider>();
        var options = services.GetService<MigrationLockOptions>();
        if ((provider is null) != (options is null))
            throw new InvalidOperationException("Migration lock provider and options must both be registered.");

        IMigrationLockLease? lease = null;
        Exception? failure = null;
        AsyncServiceScope? scope = null;
        try
        {
            if (provider is not null && options is not null)
            {
                Validate(options);
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                wait.CancelAfter(options.AcquisitionTimeout);
                lease = await provider.AcquireAsync(options.ResourceKey, options.LeaseDuration, wait.Token);
                ArgumentNullException.ThrowIfNull(lease);
                wait.Token.ThrowIfCancellationRequested();
            }

            cancellationToken.ThrowIfCancellationRequested();
            lease?.Lost.ThrowIfCancellationRequested();
            scope = scopes.CreateAsyncScope();
            operation(scope.Value.ServiceProvider.GetRequiredService<IMigrationRunner>());
            cancellationToken.ThrowIfCancellationRequested();
            lease?.Lost.ThrowIfCancellationRequested();
        }
        catch (Exception error)
        {
            failure = error;
        }

        try
        {
            if (scope is not null)
                await scope.Value.DisposeAsync();
        }
        catch (Exception error)
        {
            failure = failure is null ? error : new AggregateException(failure, error);
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            lease?.Lost.ThrowIfCancellationRequested();
        }
        catch (Exception error)
        {
            if (failure is null)
                failure = error;
        }

        try
        {
            if (lease is not null)
                await lease.DisposeAsync();
        }
        catch (Exception error)
        {
            failure = failure is null ? error : new AggregateException(failure, error);
        }

        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void Validate(MigrationLockOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ResourceKey) ||
            options.ResourceKey.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or ':' or '.')))
            throw new ArgumentException("Migration lock resource key must contain only ASCII letters, digits, '-', '_', ':', or '.'.");
        if (options.AcquisitionTimeout <= TimeSpan.Zero || options.AcquisitionTimeout.TotalMilliseconds > uint.MaxValue - 1 ||
            options.LeaseDuration <= TimeSpan.Zero || options.LeaseDuration.TotalMilliseconds > uint.MaxValue - 1)
            throw new ArgumentOutOfRangeException(nameof(options), "Migration lock durations must be positive and bounded.");
    }
}

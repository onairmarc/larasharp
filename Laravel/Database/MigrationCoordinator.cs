using System.Runtime.ExceptionServices;
using FluentMigrator.Runner;
using Laravel.Database.Internal;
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
    public Task MigrateUpAsync(CancellationToken cancellationToken = default)
        => RunAsync(runner => runner.MigrateUp(), false, cancellationToken);

    public Task RollbackAsync(int steps, CancellationToken cancellationToken = default)
        => RunAsync(runner => runner.Rollback(steps), true, cancellationToken);

    public Task RollbackToVersionAsync(long version, CancellationToken cancellationToken = default)
        => RunAsync(runner => runner.RollbackToVersion(version), true, cancellationToken);

    private async Task RunAsync(Action<IMigrationRunner> operation, bool validateRollback, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var provider = services.GetService<IMigrationLockProvider>();
        var options = services.GetService<MigrationLockOptions>();
        if (provider is null != options is null)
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
            var scopedServices = scope.Value.ServiceProvider;
            var runner = scopedServices.GetRequiredService<IMigrationRunner>();
            scopedServices.GetService<MigrationIdentityReservations>()?.ValidateAndReserve();
            if (validateRollback)
                ValidateRollback(runner, scopedServices.GetRequiredService<IVersionLoader>());

            cancellationToken.ThrowIfCancellationRequested();
            lease?.Lost.ThrowIfCancellationRequested();
            operation(runner);
            cancellationToken.ThrowIfCancellationRequested();
            lease?.Lost.ThrowIfCancellationRequested();
        }
        catch (Exception error)
        {
            if (MigrationFailureContext.Find(error) is null && scope is not null &&
                scope.Value.ServiceProvider.GetService<MigrationFailureTracker>()?.Current is { } context)
                MigrationFailureContext.Attach(error, context);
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
            failure ??= error;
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

    private static void ValidateRollback(IMigrationRunner runner, IVersionLoader versions)
    {
        var migrations = runner.MigrationLoader.LoadMigrations();
        foreach (var version in versions.VersionInfo.AppliedMigrations())
        {
            if (migrations.ContainsKey(version))
                continue;

            var error = new InvalidOperationException($"Applied migration version {version} is missing from the migration catalog.");
            MigrationFailureContext.Attach(error, new MigrationFailureContext(version, null, null));

            throw error;
        }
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
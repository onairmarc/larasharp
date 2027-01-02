using System.Runtime.ExceptionServices;
using LaraSharp.Database.Schemas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace LaraSharp.Database.Migrations;

public sealed class MigrationRunner(DbContext context, MigrationRegistry registry, IDatabaseProvider provider)
{
    public MigrationRunner(DbContext context, MigrationRegistry registry) : this(context, registry, new MySqlDatabaseProvider())
    {
    }

    public async Task<int> MigrateAsync(CancellationToken cancellationToken = default)
    {
        CheckProvider();
        var migrations = CreateMigrations();

        return await WithConnectionAsync(async historyContext =>
        {
            var historyExists = await provider.HistoryExistsAsync(context, cancellationToken);
            var history = historyExists ? await HistorySnapshot.ReadAsync(historyContext, cancellationToken) : new HistorySnapshot();
            var pending = registry.Registrations.Where(entry => !history.Names.Contains(entry.Name)).ToArray();
            await provider.PreflightAsync(context, pending.Select(entry => (entry.Name, migrations[entry.Name])).ToArray(), true, cancellationToken);

            if (!historyExists)
            {
                await provider.EnsureHistoryTableAsync(context, HistoryTableOperations(provider.EfProviderName), cancellationToken);
            }

            if (pending.Length == 0)
            {
                return 0;
            }

            var batch = checked((history.MaximumBatch ?? 0) + 1);

            foreach (var entry in pending)
            {
                await RunMigrationAsync(historyContext, entry.Name, migrations[entry.Name], (batch, null), cancellationToken);
            }

            return pending.Length;
        }, cancellationToken);
    }

    public async Task<int> RollbackAsync(CancellationToken cancellationToken = default)
    {
        CheckProvider();
        var migrations = CreateMigrations();

        return await WithConnectionAsync(async historyContext =>
        {
            if (!await provider.HistoryExistsAsync(context, cancellationToken))
            {
                return 0;
            }

            var history = historyContext.Set<HistoryEntry>();
            var latest = await history
                .Where(row => row.Batch == history.Max(entry => (int?)entry.Batch))
                .OrderByDescending(row => row.Id)
                .Select(row => new { row.Id, row.Name })
                .ToArrayAsync(cancellationToken);

            if (latest.Length == 0)
            {
                return 0;
            }

            foreach (var row in latest)
            {
                if (!migrations.ContainsKey(row.Name))
                {
                    throw new InvalidOperationException($"Cannot roll back migration '{row.Name}': its registration is missing.");
                }
            }

            await provider.PreflightAsync(context, latest.Select(row => (row.Name, migrations[row.Name])).ToArray(), false, cancellationToken);

            foreach (var row in latest)
            {
                await RunMigrationAsync(historyContext, row.Name, migrations[row.Name], (null, row.Id), cancellationToken);
            }

            return latest.Length;
        }, cancellationToken);
    }

    private void CheckProvider()
    {
        if (!string.Equals(context.Database.ProviderName, provider.EfProviderName, StringComparison.Ordinal))
        {
            throw new NotSupportedException($"Database provider '{provider.EfProviderName}' does not match the configured EF provider '{context.Database.ProviderName ?? "(none)"}'.");
        }
    }

    private Dictionary<string, Migration> CreateMigrations()
        => registry.Registrations.ToDictionary(entry => entry.Name, entry =>
        {
            var migration = entry.CreateMigration();
            migration.ActiveProvider = provider.EfProviderName;

            return migration;
        }, StringComparer.Ordinal);

    private static IReadOnlyList<MigrationOperation> HistoryTableOperations(string provider)
    {
        var builder = new MigrationBuilder(provider);
        new Schema(builder).Create("migrations", table =>
        {
            table.Id();
            table.String("migration").NativeOperation.MaxLength = null;
            table.Int("batch");
        });

        return builder.Operations;
    }

    private async Task<T> WithConnectionAsync<T>(Func<MigrationHistoryContext, Task<T>> action, CancellationToken cancellationToken)
    {
        await context.Database.OpenConnectionAsync(cancellationToken);
        Exception? failure = null;
        T result = default!;
        MigrationHistoryContext? historyContext = null;

        try
        {
            var extension = RelationalOptionsExtension.Extract(context.GetService<IDbContextOptions>())
                .WithConnection(context.Database.GetDbConnection())
                .WithExecutionStrategyFactory(null);
            var options = new DbContextOptions<MigrationHistoryContext>(
                new Dictionary<Type, IDbContextOptionsExtension> { [extension.GetType()] = extension });
            historyContext = new MigrationHistoryContext(options);
            historyContext.Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;

            if (context.Database.CurrentTransaction is { } transaction)
            {
                await historyContext.Database.UseTransactionAsync(transaction.GetDbTransaction(), cancellationToken);
            }

            result = await action(historyContext);
        }
        catch (Exception error)
        {
            failure = error;
        }

        if (historyContext is not null)
        {
            try
            {
                await historyContext.DisposeAsync();
            }
            catch (Exception cleanup)
            {
                failure = failure is null ? cleanup : new AggregateException("Migration operation and history cleanup failed.", failure, cleanup);
            }
        }

        try
        {
            await context.Database.CloseConnectionAsync();
        }
        catch (Exception cleanup) when (failure is not null)
        {
            throw new AggregateException("Migration operation and connection cleanup failed.", failure, cleanup);
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }

        return result;
    }

    private async Task RunMigrationAsync(
        MigrationHistoryContext historyContext, string name, Migration migration, (int? Batch, long? Id) history, CancellationToken cancellationToken)
    {
        var up = history.Batch.HasValue;

        try
        {
            migration.ActiveProvider = provider.EfProviderName;
            var operations = up ? migration.UpOperations : migration.DownOperations;
            await provider.ExecuteAsync(context, operations, cancellationToken);

            if (history.Batch.HasValue)
            {
                historyContext.Add(new HistoryEntry { Name = name, Batch = history.Batch.Value });

                try
                {
                    await historyContext.SaveChangesAsync(cancellationToken);
                    historyContext.ChangeTracker.Clear();
                }
                catch (DbUpdateException error) when (error.InnerException is not null)
                {
                    ExceptionDispatchInfo.Capture(error.InnerException).Throw();

                    throw;
                }
            }
            else
            {
                await historyContext.Set<HistoryEntry>().Where(row => row.Id == history.Id!.Value).ExecuteDeleteAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (NotSupportedException error)
        {
            throw new NotSupportedException($"Migration '{name}' {(up ? "Up" : "Down")} failed.", error);
        }
        catch (Exception error)
        {
            throw new InvalidOperationException(
                $"Migration '{name}' {(up ? "Up" : "Down")} failed. DDL may have committed; inspect the schema and migrations history before retrying.",
                error);
        }
    }

}

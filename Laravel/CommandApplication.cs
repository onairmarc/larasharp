using Laravel.Database;
using Laravel.Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using System.Runtime.ExceptionServices;
using Spectre.Console.Cli;

namespace Laravel;

public sealed class CommandApplication(string[] args, Action<ApplicationBuilder> configure)
{
    private int _started;
    public Exception? Error { get; private set; }

    public async Task<int> RunAsync()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
            throw new InvalidOperationException("A command application can run only once.");

        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(configure);

        if (args.Length == 0 || args[0].StartsWith('-') || args[0].StartsWith('/') || args[0].Contains('='))
        {
            var builder = Application.Configure(args);
            configure(builder);
            if (builder.MigrateOnStartup)
            {
                builder.NativeBuilder.Logging.AddFilter("FluentMigrator", LogLevel.None);
                builder.NativeBuilder.Services.AddSingleton<StartupMigration>();
            }

            var app = await builder.BuildAsync();

            try
            {
                if (builder.MigrateOnStartup)
                    await app
                        .NativeApp
                        .Services
                        .GetRequiredService<StartupMigration>()
                        .StartAsync(app.NativeApp.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);

                await app.RunAsync();
            }
            catch (Exception runError)
            {
                try
                {
                    await app.DisposeAsync();
                }
                catch (Exception cleanupError)
                {
                    throw new AggregateException(runError, cleanupError);
                }
                throw;
            }
            await app.DisposeAsync();
            return 0;
        }

        var separator = Array.IndexOf(args, "--");
        var commandArgs = separator < 0 ? args : args[..separator];
        var hostArgs = separator < 0 ? [] : args[(separator + 1)..];
        var executor = new MigrationCommandExecutor(hostArgs, configure, error => Error = error);
        var commands = new CommandApp();
        commands.Configure(config =>
        {
            config.UseStrictParsing();
            config.AddAsyncDelegate("migrate", (_, _) => executor.RunAsync(false));
            config.AddAsyncDelegate("migrate:rollback", (_, _) => executor.RunAsync(true));
        });
        return await commands.RunAsync(commandArgs);
    }
}

internal sealed class StartupMigration(MigrationCoordinator coordinator, ILogger<StartupMigration> logger)
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        Exception? failure = null;
        try
        {
            await coordinator.MigrateUpAsync(cancellationToken);
        }
        catch (Exception error)
        {
            failure = error;
        }

        if (failure is not null)
        {
            logger.LogError("[Laravel] Startup migration failed: {Direction}; error type: {ErrorType}", "up", failure.GetType().Name);
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

}

internal sealed class MigrationCommandExecutor(string[] hostArgs, Action<ApplicationBuilder> configure, Action<Exception> recordError)
{
    public async Task<int> RunAsync(bool rollback)
    {
        try
        {
            return await RunMigrationAsync(rollback);
        }
        catch (Exception error)
        {
            recordError(error);
            throw new InvalidOperationException("Migration command failed.", error);
        }
    }

    private async Task<int> RunMigrationAsync(bool rollback)
    {
        var builder = Application.Configure(hostArgs);
        configure(builder);
        builder.NativeBuilder.Logging.AddFilter("FluentMigrator", LogLevel.None);
        var app = await builder.BuildAsync();
        Exception? failure = null;
        try
        {
            var runner = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();
            if (rollback)
                await runner.RollbackAsync(1);
            else
                await runner.MigrateUpAsync();
        }
        catch (Exception error)
        {
            failure = error;
        }

        var logger = app.NativeApp.Services.GetRequiredService<ILogger<CommandApplication>>();
        if (failure is not null)
        {
            recordError(failure);
            logger.LogError("[Laravel] Migration command failed: {Direction}; error type: {ErrorType}",
                rollback ? "down" : "up", failure.GetType().Name);
        }

        try
        {
            await app.DisposeAsync();
        }
        catch (Exception cleanupError)
        {
            if (failure is not null)
                throw new AggregateException(failure, cleanupError);

            logger.LogError("[Laravel] Migration command cleanup failed: {Direction}; error type: {ErrorType}",
                rollback ? "down" : "up", cleanupError.GetType().Name);

            throw;
        }

        return failure is null
            ? 0
            : 1;
    }
}

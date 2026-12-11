using System.Runtime.ExceptionServices;
using Laravel.Database;
using Laravel.Database.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Spectre.Console.Cli;

namespace Laravel.Foundation;

internal sealed class CommandDispatcher(ApplicationOptions options, Action<ApplicationBuilder> configure)
{

    private readonly Func<string, Stream>? _createPublicationFile;
    private readonly TextWriter? _publicationError;
    private int _started;

    internal CommandDispatcher(ApplicationOptions options, Action<ApplicationBuilder> configure, Func<string, Stream> createPublicationFile,
        TextWriter? publicationError = null) : this(options, configure)
    {
        _createPublicationFile = createPublicationFile;
        _publicationError = publicationError;
    }

    internal CommandDispatcher(ApplicationOptions options, Action<ApplicationBuilder> configure, TextWriter publicationError) : this(options, configure)
    {
        _publicationError = publicationError;
    }
    public Exception? Error { get; private set; }

    public async Task<int> RunAsync()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
            throw new InvalidOperationException("A command application can run only once.");

        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(configure);

        var args = options.Args.ToArray();
        if (args.Length == 0 || args[0].StartsWith('-') || args[0].StartsWith('/') || args[0].Contains('='))
            return await RunWebAsync();

        var separator = Array.IndexOf(args, "--");
        var commandArgs = separator < 0
            ? args
            : args[..separator];

        var hostArgs = separator < 0
            ? []
            : args[(separator + 1)..];

        var hostOptions = options.WithArgs(hostArgs);
        var executor = new MigrationCommandExecutor(hostOptions, configure, error => Error = error);
        var commands = new CommandApp();
        commands.Configure(config =>
        {
            config.UseStrictParsing();
            config.AddAsyncDelegate("migrate", (_, _) => executor.RunAsync(false));
            config.AddAsyncDelegate("migrate:rollback", (_, _) => executor.RunAsync(true));
            config.AddAsyncDelegate<PublishMigrationSettings>("migrate:publish", async (_, settings, _) =>
            {
                var stage = PublicationStage.Validation;
                try
                {
                    if (!HasSingleOption(commandArgs, "--package") ||
                        !HasSingleOption(commandArgs, "--project") ||
                        string.IsNullOrWhiteSpace(settings.Package) || string.IsNullOrWhiteSpace(settings.Project))
                        throw new ArgumentException("Specify one nonempty package and project.");

                    stage = PublicationStage.Configuration;
                    var builder = Application.Configure(hostOptions);

                    configure(builder);

                    stage = PublicationStage.Publication;
                    if (_createPublicationFile is null)
                        await MigrationPublisher.PublishAsync(builder.NativeBuilder.Services, settings.Package, settings.Project);
                    else
                        await MigrationPublisher.PublishAsync(builder.NativeBuilder.Services, settings.Package, settings.Project, _createPublicationFile);

                    return 0;
                }
                catch (Exception error)
                {
                    Error = error;
                    var cancellationToken = CancellationToken.None;
                    await (_publicationError ?? Console.Error).WriteLineAsync($"Migration publication {stage.ToString().ToLowerInvariant()} failed: {error.GetType().Name}.", cancellationToken);
                    await (_publicationError ?? Console.Error).WriteLineAsync(
                        "Migration publication failed. If files were created, inspect the reported paths for incomplete files before retrying.", cancellationToken);

                    return 1;
                }
            });
        });

        return await commands.RunAsync(commandArgs);
    }

    private static bool HasSingleOption(string[] arguments, string option)
        => arguments.Count(value => value == option || value.StartsWith(option + "=", StringComparison.Ordinal)) == 1;

    private async Task<int> RunWebAsync()
    {
        var builder = Application.Configure(options);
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

    private enum PublicationStage
    {
        Validation,
        Configuration,
        Publication
    }
}

public sealed class PublishMigrationSettings : CommandSettings
{
    [CommandOption("--package <PACKAGE>", true)]
    public string Package { get; init; } = "";

    [CommandOption("--project <PROJECT>", true)]
    public string Project { get; init; } = "";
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
            var context = MigrationFailureContext.Find(failure);
            logger.LogError("[Laravel] Startup migration failed: {Direction}; error type: {ErrorType}; version: {Version}; origin: {Origin}; migration ID: {MigrationId}",
                "up", failure.GetType().Name, context?.Version, context?.Origin, context?.MigrationId);
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}

internal sealed class MigrationCommandExecutor(ApplicationOptions options, Action<ApplicationBuilder> configure, Action<Exception> recordError)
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
        var builder = Application.Configure(options);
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

        var logger = app.NativeApp.Services.GetRequiredService<ILogger<Application>>();
        if (failure is not null)
        {
            recordError(failure);
            var context = MigrationFailureContext.Find(failure);
            logger.LogError("[Laravel] Migration command failed: {Direction}; error type: {ErrorType}; version: {Version}; origin: {Origin}; migration ID: {MigrationId}",
                rollback ? "down" : "up", failure.GetType().Name, context?.Version, context?.Origin, context?.MigrationId);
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
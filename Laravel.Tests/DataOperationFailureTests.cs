using FluentMigrator.Runner.Generators.SQLite;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Laravel.Tests;

public class DataOperationFailureTests
{
    [Fact]
    public async Task Insert_GeneratorFailure_PropagatesAndRollsBack()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var failure = new InvalidOperationException("generator failure");
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<GeneratorFailureMigration>();
            });
        builder.NativeBuilder.Services.Replace(ServiceDescriptor.Scoped<SQLiteGenerator>(_ => new FailingDataGenerator(failure)));
        await using var app = await builder.BuildAsync();

        var actual = await Assert.ThrowsAnyAsync<Exception>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        Assert.Same(failure, actual);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'generator_target'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ConnectionCallback_AndScopeCleanupFailure_PreserveBothWhileLeaseHeld()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var lease = new DataFailureLease();
        var operationError = new InvalidOperationException("operation");
        var cleanupError = new InvalidOperationException("cleanup");
        var operationHeld = false;
        var cleanupHeld = false;
        var callbacks = new DataFailureCallbacks(operationError, cleanupError, () => operationHeld = lease.Held, () => cleanupHeld = lease.Held);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<DataOperationCleanupFailureMigration>();
            });
        builder.NativeBuilder.Services.AddSingleton(callbacks);
        builder.NativeBuilder.Services.AddSingleton<IMigrationLockProvider>(lease);
        builder.NativeBuilder.Services.AddSingleton(new MigrationLockOptions("test:data", TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1)));
        await using var app = await builder.BuildAsync();

        var error = await Assert.ThrowsAsync<AggregateException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        Assert.Same(operationError, error.InnerExceptions[0]);
        Assert.Same(cleanupError, error.InnerExceptions[1]);
        Assert.True(operationHeld);
        Assert.True(cleanupHeld);
        Assert.False(lease.Held);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'callback_partial'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DataFailure_CommandAndStartup_LogOnceWithoutSensitiveValues(bool startup)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        using var logs = new DataLogCapture();
        var app = Application.ConfigureCommands(startup ? [] : ["migrate"], builder =>
        {
            builder.NativeBuilder.Logging.ClearProviders();
            builder.NativeBuilder.Logging.AddProvider(logs);
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                options =>
                {
                    options.UseProvider(new SqliteMigrationProvider(), connectionString);
                    options.AddMigration<SecretCallbackFailureMigration>();
                },
                migrateOnStartup: startup);
        });

        if (startup)
            await Assert.ThrowsAnyAsync<Exception>(() => app.RunAsync());
        else
            Assert.NotEqual(0, await app.RunAsync());

        var entry = Assert.Single(logs.Entries, entry => entry.Level == LogLevel.Error);
        Assert.Contains("20261210011", entry.Message);
        Assert.Null(entry.Exception);
        var values = string.Join(" ", logs.Entries.Select(entry => entry.Message));
        Assert.DoesNotContain(connectionString, values);
        Assert.DoesNotContain("private_sql_marker", values);
        Assert.DoesNotContain("exception_secret_marker", values);
    }
}

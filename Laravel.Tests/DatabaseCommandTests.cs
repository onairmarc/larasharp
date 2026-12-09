using FluentMigrator.Runner;
using FluentMigrator.Runner.Initialization;
using Laravel.Foundation;
using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Laravel.Routing;
using Xunit;

namespace Laravel.Tests;

public class DatabaseCommandTests
{
    [Fact]
    public async Task Commands_MigrateAndRollback_UseNativeHistory()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        void Configure(ApplicationBuilder builder) => builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            runner => runner.AddSQLite().WithGlobalConnectionString(connectionString)
                .ScanIn(typeof(DatabaseRegistrationTests.NativeMigration).Assembly).For.Migrations());

        Assert.Equal(0, await Application.ConfigureCommands(["migrate"], Configure).RunAsync());
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM VersionInfo WHERE Version = 20261208001";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await Application.ConfigureCommands(["migrate:rollback"], Configure).RunAsync());
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'native_items'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("migrate", "--bad")]
    [InlineData("unknown", "")]
    public async Task Commands_InvalidInput_DoesNotConfigureHost(string command, string option)
    {
        var configured = false;
        var arguments = option.Length == 0 ? new[] { command } : [command, option];
        var exitCode = await Application.ConfigureCommands(arguments, _ => configured = true).RunAsync();
        Assert.NotEqual(0, exitCode);
        Assert.False(configured);
    }

    [Fact]
    public async Task Commands_Help_DoesNotConfigureHost()
    {
        var configured = false;
        Assert.Equal(0, await Application.ConfigureCommands(["migrate", "--help"], _ => configured = true).RunAsync());
        Assert.False(configured);
    }

    [Fact]
    public async Task Commands_HostOverrides_ReachConfiguration()
    {
        string? environment = null;
        string? value = null;
        var result = await Application.ConfigureCommands(["migrate", "--", "--environment", "Development", "Example=command"], builder =>
        {
            environment = builder.NativeBuilder.Environment.EnvironmentName;
            value = builder.NativeBuilder.Configuration["Example"];
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(options => options.UseInMemoryDatabase("commands"));
        }).RunAsync();
        Assert.Equal("Development", environment);
        Assert.Equal("command", value);
        Assert.NotEqual(0, result);
    }

    [Fact]
    public async Task Commands_MigrationFailure_ReturnsFailureAndDisposesWithoutStartingHost()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var sql = connection.CreateCommand();
        sql.CommandText = "CREATE TABLE native_items (id INTEGER PRIMARY KEY)";
        await sql.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var probe = new LifetimeProbe();

        var exitCode = await Application.ConfigureCommands(["migrate"], builder =>
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                runner => runner.AddSQLite().WithGlobalConnectionString(connectionString)
                    .ScanIn(typeof(DatabaseRegistrationTests.NativeMigration).Assembly).For.Migrations());
            builder.NativeBuilder.Services.AddSingleton<IMigrationSourceItem>(_ => probe);
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(probe);
        }).RunAsync();

        Assert.NotEqual(0, exitCode);
        Assert.False(probe.Started);
        Assert.True(probe.Disposed);
        sql.CommandText = "SELECT COUNT(*) FROM VersionInfo";
        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WebMode_NativeArguments_StartsHost()
    {
        string? urls = null;
        string? value = null;
        var result = await Application.ConfigureCommands(["--urls", "http://localhost:5001", "Example=web"], builder =>
        {
            urls = builder.NativeBuilder.Configuration["urls"];
            value = builder.NativeBuilder.Configuration["Example"];
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddHostedService<StopOnStart>();
        }).RunAsync();
        Assert.Equal(0, result);
        Assert.Equal("http://localhost:5001", urls);
        Assert.Equal("web", value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WebMode_StartupMigration_ControlsNativeHistory(bool enabled)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var sawTableAtStartup = false;
        void Configure(ApplicationBuilder builder)
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                runner => runner.AddSQLite().WithGlobalConnectionString(connectionString)
                    .ScanIn(typeof(DatabaseRegistrationTests.NativeMigration).Assembly).For.Migrations(),
                migrateOnStartup: enabled);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () =>
                {
                    using var sql = connection.CreateCommand();
                    sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'native_items'";
                    sawTableAtStartup = (long)sql.ExecuteScalar()! == 1;
                }));
        }

        Assert.Equal(0, await Application.ConfigureCommands([], Configure).RunAsync());
        Assert.Equal(enabled, sawTableAtStartup);
        await using var command = connection.CreateCommand();
        if (enabled)
        {
            command.CommandText = "SELECT COUNT(*) FROM VersionInfo WHERE Version = 20261208001";
            Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
            Assert.Equal(0, await Application.ConfigureCommands(["migrate:rollback"], Configure).RunAsync());
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'native_items'";
            Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        }
        Assert.Equal(0, await Application.ConfigureCommands(["migrate"], Configure).RunAsync());
        command.CommandText = "SELECT COUNT(*) FROM VersionInfo WHERE Version = 20261208001";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WebMode_MigrationAndCleanupFail_PreventsHostStartAndPreservesErrors()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var sql = connection.CreateCommand();
        sql.CommandText = "CREATE TABLE native_items (id INTEGER PRIMARY KEY)";
        await sql.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var started = false;
        var app = Application.ConfigureCommands([], builder =>
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                runner => runner.AddSQLite().WithGlobalConnectionString(connectionString)
                    .ScanIn(typeof(DatabaseRegistrationTests.NativeMigration).Assembly).For.Migrations(),
                migrateOnStartup: true);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddScoped<IMigrationSourceItem, FailingCleanup>();
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () => started = true));
        });
        var error = await Assert.ThrowsAsync<AggregateException>(() => app.RunAsync());
        Assert.Equal(2, error.InnerExceptions.Count);
        Assert.IsType<SqliteException>(error.InnerExceptions[0].InnerException);
        Assert.Equal("Cleanup failed.", Assert.IsType<InvalidOperationException>(error.InnerExceptions[1]).Message);
        Assert.False(started);
    }

    [Fact]
    public async Task WebMode_MigrationCancelled_DisposesScopeAndPreventsHostStart()
    {
        var disposed = false;
        var started = false;
        var app = Application.ConfigureCommands([], builder =>
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite("Data Source=:memory:"),
                runner => runner.AddSQLite().WithGlobalConnectionString("Data Source=:memory:"),
                migrateOnStartup: true);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddScoped<IMigrationSourceItem>(_ => new CancelledSource(() => disposed = true));
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () => started = true));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => app.RunAsync());
        Assert.True(disposed);
        Assert.False(started);
    }

    [Fact]
    public async Task WebMode_CancelledBeforeMigration_DoesNotResolveRunnerOrStartHost()
    {
        var resolved = false;
        var started = false;
        var app = Application.ConfigureCommands([], builder =>
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite("Data Source=:memory:"),
                runner => runner.AddSQLite().WithGlobalConnectionString("Data Source=:memory:"),
                migrateOnStartup: true);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddSingleton<IRouteDefinition>(provider =>
                new CancelBeforeStartup(provider.GetRequiredService<IHostApplicationLifetime>()));
            builder.NativeBuilder.Services.AddScoped<IMigrationSourceItem>(_ =>
            {
                resolved = true;
                return new CancelledSource(() => { });
            });
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () => started = true));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => app.RunAsync());
        Assert.False(resolved);
        Assert.False(started);
    }

    [Fact]
    public async Task WebMode_CancelledDuringMigration_CompletesNativeRunThenDisposesAndDoesNotStartHost()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var disposed = false;
        var started = false;
        var app = Application.ConfigureCommands([], builder =>
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                runner => runner.AddSQLite().WithGlobalConnectionString(connectionString),
                migrateOnStartup: true);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddScoped<IMigrationSourceItem>(provider =>
                new CancelDuringMigration(provider.GetRequiredService<IHostApplicationLifetime>(), () => disposed = true));
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () => started = true));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => app.RunAsync());
        Assert.True(disposed);
        Assert.False(started);
        await using var sql = connection.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM VersionInfo WHERE Version = 20261208001";
        Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WebMode_CancelledAfterMigrationDuringCleanup_DoesNotStartHost()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var disposed = false;
        var started = false;
        var app = Application.ConfigureCommands([], builder =>
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                runner => runner.AddSQLite().WithGlobalConnectionString(connectionString),
                migrateOnStartup: true);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddScoped<IMigrationSourceItem>(provider =>
                new CancelOnCleanup(provider.GetRequiredService<IHostApplicationLifetime>(), () => disposed = true));
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () => started = true));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => app.RunAsync());
        Assert.True(disposed);
        Assert.False(started);
        await using var sql = connection.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM VersionInfo WHERE Version = 20261208001";
        Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    private sealed class CancelOnCleanup(IHostApplicationLifetime lifetime, Action onDispose) : IMigrationSourceItem, IDisposable
    {
        public IEnumerable<Type> MigrationTypeCandidates => [typeof(DatabaseRegistrationTests.NativeMigration)];
        public void Dispose()
        {
            onDispose();
            lifetime.StopApplication();
        }
    }

    private sealed class CancelBeforeStartup : IRouteDefinition
    {
        public CancelBeforeStartup(IHostApplicationLifetime lifetime) => lifetime.StopApplication();
        public void Map(Router routes) { }
    }

    private sealed class CancelDuringMigration(IHostApplicationLifetime lifetime, Action onDispose) : IMigrationSourceItem, IDisposable
    {
        public IEnumerable<Type> MigrationTypeCandidates
        {
            get
            {
                lifetime.StopApplication();
                return [typeof(DatabaseRegistrationTests.NativeMigration)];
            }
        }
        public void Dispose() => onDispose();
    }

    private sealed class CancelledSource(Action onDispose) : IMigrationSourceItem, IDisposable
    {
        public IEnumerable<Type> MigrationTypeCandidates => throw new OperationCanceledException();
        public void Dispose() => onDispose();
    }

    private sealed class CheckOnStart(IHostApplicationLifetime lifetime, Action check) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            check();
            lifetime.ApplicationStarted.Register(lifetime.StopApplication);
            return Task.CompletedTask;
        }
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task Commands_OperationAndCleanupFail_PreservesBothErrors()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var sql = connection.CreateCommand();
        sql.CommandText = "CREATE TABLE native_items (id INTEGER PRIMARY KEY)";
        await sql.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var command = Application.ConfigureCommands(["migrate"], builder =>
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                runner => runner.AddSQLite().WithGlobalConnectionString(connectionString)
                    .ScanIn(typeof(DatabaseRegistrationTests.NativeMigration).Assembly).For.Migrations());
            builder.NativeBuilder.Services.AddScoped<IMigrationSourceItem, FailingCleanup>();
        });

        Assert.NotEqual(0, await command.RunAsync());
        var errors = Assert.IsType<AggregateException>(command.Error);
        Assert.Equal(2, errors.InnerExceptions.Count);
        Assert.IsType<InvalidOperationException>(errors.InnerExceptions[1]);
    }

    private sealed class FailingCleanup : IMigrationSourceItem, IDisposable
    {
        public IEnumerable<Type> MigrationTypeCandidates => [];
        public void Dispose() => throw new InvalidOperationException("Cleanup failed.");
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

    private sealed class LifetimeProbe : IMigrationSourceItem, IHostedService, IDisposable
    {
        public bool Started { get; private set; }
        public bool Disposed { get; private set; }
        public IEnumerable<Type> MigrationTypeCandidates => [];
        public Task StartAsync(CancellationToken cancellationToken)
        {
            Started = true;
            return Task.CompletedTask;
        }
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void Dispose() => Disposed = true;
    }
}

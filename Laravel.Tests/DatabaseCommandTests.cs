using Laravel.Database;
using Laravel.Foundation;
using Laravel.Tests.TestSupport;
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
    private static void ConfigureMigration(
        ApplicationBuilder builder, string connectionString, bool startup = false, Action? onUp = null, Action? onDispose = null)
    {
        builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<CommandOwnedMigration>();
            },
            migrateOnStartup: startup);
        builder.NativeBuilder.Services.AddSingleton(new CommandMigrationCallbacks(onUp ?? (() => { }), onDispose ?? (() => { })));
    }

    [Fact]
    public async Task Commands_MigrateAndRollback_UseNativeHistory()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        void Configure(ApplicationBuilder builder)
        {
            ConfigureMigration(builder, connectionString);
        }

        Assert.Equal(0, await Application.RunAsync(["migrate"], Configure));
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261208001";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await Application.RunAsync(["migrate:rollback"], Configure));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'native_items'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("web")]
    [InlineData("migrate")]
    [InlineData("migrate:rollback")]
    public async Task Commands_Options_PreserveHostSettingsAndHostArguments(string mode)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var webRoot = Path.Combine(directory.FullName, "wwwroot");
            Directory.CreateDirectory(webRoot);
            var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            if (mode == "migrate:rollback")
                Assert.Equal(0, await Application.RunAsync(["migrate"], builder => ConfigureMigration(builder, connectionString)));

            var args = mode == "web" ? new[] { "Example=command" } : [mode, "--", "Example=command"];
            var options = new ApplicationOptions(args)
            {
                ApplicationName = typeof(DatabaseCommandTests).Assembly.GetName().Name,
                EnvironmentName = "OptionsEnvironment",
                ContentRootPath = directory.FullName,
                WebRootPath = webRoot,
            };
            var configured = false;
            var result = await Application.RunAsync(options, builder =>
            {
                configured = true;
                Assert.Equal(options.ApplicationName, builder.NativeBuilder.Environment.ApplicationName);
                Assert.Equal(options.EnvironmentName, builder.NativeBuilder.Environment.EnvironmentName);
                Assert.Equal(directory.FullName, builder.NativeBuilder.Environment.ContentRootPath);
                Assert.Equal(webRoot, builder.NativeBuilder.Environment.WebRootPath);
                Assert.Equal("command", builder.NativeBuilder.Configuration["Example"]);
                if (mode == "web")
                {
                    builder.NativeBuilder.WebHost.UseTestServer();
                    builder.NativeBuilder.Services.AddHostedService<StopOnStart>();
                }
                else
                    ConfigureMigration(builder, connectionString);
            });
            Assert.Equal(0, result);
            Assert.True(configured);
            if (mode != "web")
            {
                await using var sql = connection.CreateCommand();
                sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'native_items'";
                Assert.Equal(mode == "migrate" ? 1L : 0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task Commands_OptionsEnvironment_OverridesHostArguments()
    {
        var options = new ApplicationOptions(["migrate", "--", "--environment", "ArgumentEnvironment"])
        {
            EnvironmentName = "OptionsEnvironment",
        };
        var configured = false;
        var result = await Application.RunAsync(options, builder =>
        {
            configured = true;
            Assert.Equal("OptionsEnvironment", builder.NativeBuilder.Environment.EnvironmentName);
            Assert.Equal("ArgumentEnvironment", builder.NativeBuilder.Configuration["environment"]);
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(settings => settings.UseInMemoryDatabase("commands"));
        });
        Assert.True(configured);
        Assert.NotEqual(0, result);
    }

    [Theory]
    [InlineData("migrate", "--bad")]
    [InlineData("unknown", "")]
    public async Task Commands_InvalidInput_DoesNotConfigureHost(string command, string option)
    {
        var configured = false;
        var arguments = option.Length == 0 ? new[] { command } : [command, option];
        var exitCode = await Application.RunAsync(arguments, _ => configured = true);
        Assert.NotEqual(0, exitCode);
        Assert.False(configured);
    }

    [Fact]
    public async Task Commands_Help_DoesNotConfigureHost()
    {
        var configured = false;
        Assert.Equal(0, await Application.RunAsync(["migrate", "--help"], _ => configured = true));
        Assert.False(configured);
    }

    [Fact]
    public async Task Commands_HostOverrides_ReachConfiguration()
    {
        string? environment = null;
        string? value = null;
        var result = await Application.RunAsync(["migrate", "--", "--environment", "Development", "Example=command"], builder =>
        {
            environment = builder.NativeBuilder.Environment.EnvironmentName;
            value = builder.NativeBuilder.Configuration["Example"];
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(options => options.UseInMemoryDatabase("commands"));
        });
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

        var exitCode = await Application.RunAsync(["migrate"], builder =>
        {
            ConfigureMigration(builder, connectionString, onDispose: probe.MarkDisposed);
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(probe);
        });

        Assert.NotEqual(0, exitCode);
        Assert.False(probe.Started);
        Assert.True(probe.Disposed);
        sql.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WebMode_NativeArguments_StartsHost()
    {
        string? urls = null;
        string? value = null;
        var result = await Application.RunAsync(["--urls", "http://localhost:5001", "Example=web"], builder =>
        {
            urls = builder.NativeBuilder.Configuration["urls"];
            value = builder.NativeBuilder.Configuration["Example"];
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddHostedService<StopOnStart>();
        });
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
            ConfigureMigration(builder, connectionString, enabled);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () =>
                {
                    using var sql = connection.CreateCommand();
                    sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'native_items'";
                    sawTableAtStartup = (long)sql.ExecuteScalar()! == 1;
                }));
        }

        Assert.Equal(0, await Application.RunAsync([], Configure));
        Assert.Equal(enabled, sawTableAtStartup);
        await using var command = connection.CreateCommand();
        if (enabled)
        {
            command.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261208001";
            Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
            Assert.Equal(0, await Application.RunAsync(["migrate:rollback"], Configure));
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'native_items'";
            Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        }
        Assert.Equal(0, await Application.RunAsync(["migrate"], Configure));
        command.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261208001";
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
        Task<int> Run() => Application.RunAsync([], builder =>
        {
            ConfigureMigration(builder, connectionString, startup: true, onDispose: () => throw new InvalidOperationException("Cleanup failed."));
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () => started = true));
        });
        var error = await Assert.ThrowsAsync<AggregateException>(Run);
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
        Task<int> Run() => Application.RunAsync([], builder =>
        {
            ConfigureMigration(builder, "Data Source=:memory:", startup: true,
                onUp: () => throw new OperationCanceledException(), onDispose: () => disposed = true);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () => started = true));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(Run);
        Assert.True(disposed);
        Assert.False(started);
    }

    [Fact]
    public async Task WebMode_CancelledBeforeMigration_DoesNotResolveRunnerOrStartHost()
    {
        var resolved = false;
        var started = false;
        Task<int> Run() => Application.RunAsync([], builder =>
        {
            ConfigureMigration(builder, "Data Source=:memory:", startup: true);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddSingleton<IRouteDefinition>(provider =>
                new CancelBeforeStartup(provider.GetRequiredService<IHostApplicationLifetime>()));
            builder.NativeBuilder.Services.AddScoped<CommandOwnedMigration>(provider =>
            {
                resolved = true;
                return new CommandOwnedMigration(provider.GetRequiredService<CommandMigrationCallbacks>());
            });
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () => started = true));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(Run);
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
        Task<int> Run() => Application.RunAsync([], builder =>
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                configureMigrations: options =>
                {
                    options.UseProvider(new Laravel.Database.SqliteMigrationProvider(), connectionString);
                    options.AddMigration<CancelDuringOwnedMigration>();
                },
                migrateOnStartup: true);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddSingleton<Action>(() => disposed = true);
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () => started = true));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(Run);
        Assert.True(disposed);
        Assert.False(started);
        await using var sql = connection.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261208001";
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
        Task<int> Run() => Application.RunAsync([], builder =>
        {
            ConfigureMigration(builder, connectionString, startup: true);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddScoped<CommandOwnedMigration>(provider =>
            {
                var lifetime = provider.GetRequiredService<IHostApplicationLifetime>();
                return new CommandOwnedMigration(new CommandMigrationCallbacks(() => { }, () =>
                {
                    disposed = true;
                    lifetime.StopApplication();
                }));
            });
            builder.NativeBuilder.Services.AddSingleton<IHostedService>(provider =>
                new CheckOnStart(provider.GetRequiredService<IHostApplicationLifetime>(), () => started = true));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(Run);
        Assert.True(disposed);
        Assert.False(started);
        await using var sql = connection.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261208001";
        Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    private sealed class CancelBeforeStartup : IRouteDefinition
    {
        public CancelBeforeStartup(IHostApplicationLifetime lifetime) => lifetime.StopApplication();
        public void Map(Router routes) { }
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
        var command = new CommandDispatcher(new ApplicationOptions(["migrate"]), builder =>
        {
            ConfigureMigration(builder, connectionString, onDispose: () => throw new InvalidOperationException("Cleanup failed."));
        });

        Assert.NotEqual(0, await command.RunAsync());
        var errors = Assert.IsType<AggregateException>(command.Error);
        Assert.Equal(2, errors.InnerExceptions.Count);
        Assert.IsType<InvalidOperationException>(errors.InnerExceptions[1]);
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

    private sealed class LifetimeProbe : IHostedService, IDisposable
    {
        public bool Started { get; private set; }
        public bool Disposed { get; private set; }
        public void MarkDisposed() => Disposed = true;
        public Task StartAsync(CancellationToken cancellationToken)
        {
            Started = true;
            return Task.CompletedTask;
        }
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void Dispose() => Disposed = true;
    }
}

using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using LaraSharp.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;
using Migration = LaraSharp.Database.Migrations.Migration;

namespace LaraSharp.Tests.Database;

public class StartupMigrationTests
{
    [Fact]
    public async Task MigrateOnStartup_MissingDatabase_FailsBeforeBuild()
    {
        var builder = Application.Configure([]).MigrateOnStartup();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(builder.BuildAsync);
        Assert.Contains("WithDatabase", error.Message);
    }

    [Fact]
    public async Task MigrateOnStartup_UnsupportedProvider_PropagatesFailureAndDisposesScope()
    {
        var tracker = new ScopeTracker();
        var builder = Application.Configure([])
            .WithDatabase<TrackedContext>(options => options.UseSqlite("Data Source=:memory:"))
            .MigrateOnStartup();
        builder.NativeBuilder.Services.AddSingleton(_ => tracker);

        await Assert.ThrowsAsync<NotSupportedException>(builder.BuildAsync);
        Assert.True(tracker.Disposed);
        Assert.True(tracker.HostDisposed);
    }

    [Fact]
    public async Task MigrateOnStartup_FailureAndScopeDisposalFailure_PreservesBoth()
    {
        var tracker = new ScopeTracker { ThrowOnDispose = true };
        var builder = Application.Configure([])
            .WithDatabase<TrackedContext>(options => options.UseSqlite("Data Source=:memory:"))
            .MigrateOnStartup();
        builder.NativeBuilder.Services.AddSingleton(_ => tracker);

        var error = await Assert.ThrowsAsync<AggregateException>(builder.BuildAsync);
        Assert.IsType<NotSupportedException>(error.InnerExceptions[0]);
        Assert.IsType<InvalidOperationException>(error.InnerExceptions[1]);
        Assert.True(tracker.Disposed);
        Assert.True(tracker.HostDisposed);
    }

    public sealed class CreateStartupTable : Migration
    {
        protected override void Up(Schema schema)
            => schema.Create("startup_table", table => table.Id());
    }

    public sealed class ScopeTracker : IAsyncDisposable
    {
        public bool Disposed { get; set; }
        public bool HostDisposed { get; private set; }
        public bool ThrowOnDispose { get; init; }

        public ValueTask DisposeAsync()
        {
            HostDisposed = true;

            return ValueTask.CompletedTask;
        }
    }

    public sealed class BootObserver
    {
        public bool TableExists { get; set; }
    }

    public sealed class BootObserverProvider : LaraSharp.Foundation.ServiceProvider
    {
        public override void Boot(Application app)
        {
            using var scope = app.NativeApp.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<MySqlFailureContext>();
            app.NativeApp.Services.GetRequiredService<BootObserver>().TableExists = context.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS Value FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'startup_table'").Single() == 1;
        }
    }

    public sealed class TrackedContext(DbContextOptions<TrackedContext> options, ScopeTracker tracker) : DbContext(options)
    {
        public override async ValueTask DisposeAsync()
        {
            tracker.Disposed = true;
            await base.DisposeAsync();

            if (tracker.ThrowOnDispose)
            {
                throw new InvalidOperationException("Scope disposal failed.");
            }
        }
    }

    public sealed class FailingStartupMigration : Migration
    {
        protected override void Up(Schema schema)
            => schema.NativeBuilder.Sql("INSERT INTO missing_table VALUES (1)");
    }
}

public class MySqlStartupMigrationTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
{
    [Fact]
    public Task MigrateOnStartup_OptIn_AppliesMigrationsBeforeBuildReturns()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var builder = Application.Configure([])
                .WithDatabase<MySqlFailureContext>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithMigrations(new MigrationRegistry([new("startup", () => new StartupMigrationTests.CreateStartupTable())]))
                .MigrateOnStartup()
                .WithProvider<StartupMigrationTests.BootObserverProvider>();
            var observer = new StartupMigrationTests.BootObserver();
            builder.NativeBuilder.Services.AddSingleton(observer);
            await using var app = await builder.BuildAsync();
            Assert.True(observer.TableExists);
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM migrations WHERE migration = 'startup'";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)));
            command.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'startup_table'";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)));
            Assert.Throws<InvalidOperationException>(() => builder.MigrateOnStartup());
        });

    [Fact]
    public Task MigrateOnStartup_MigrationFailure_FailsBuildAndPreservesEarlierHistory()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var builder = Application.Configure([])
                .WithDatabase<MySqlFailureContext>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithMigrations(new MigrationRegistry([
                    new("a", () => new StartupMigrationTests.CreateStartupTable()),
                    new("b", () => new StartupMigrationTests.FailingStartupMigration())
                ]))
                .MigrateOnStartup();
            var error = await Assert.ThrowsAsync<InvalidOperationException>(builder.BuildAsync);
            Assert.Contains("b", error.Message);
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM migrations WHERE migration = 'a'";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)));
        });
}
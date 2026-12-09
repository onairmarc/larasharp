using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using FluentMigrator;
using FluentMigrator.Runner;
using Xunit;

namespace Laravel.Tests;

public class DatabaseRegistrationTests
{
    [Fact]
    public async Task WithDatabase_ConfiguredNativeRunner_UsesNumericVersionHistory()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(Xunit.TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<TestContext>(
            options => options.UseSqlite(connectionString),
            configureMigrations: runner => runner.AddSQLite()
                .WithGlobalConnectionString(connectionString)
                .ScanIn(typeof(NativeMigration).Assembly).For.Migrations());
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<FluentMigrator.Runner.IMigrationRunner>();

        runner.MigrateUp();
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT Version FROM VersionInfo";
        Assert.Equal(20261208001L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
        runner.Rollback(1);
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='native_items'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
    }

    [Migration(20261208001)]
    public sealed class NativeMigration : Migration
    {
        public override void Up() => Create.Table("native_items").WithColumn("id").AsInt64().PrimaryKey();
        public override void Down() => Delete.Table("native_items");
    }

    [Fact]
    public async Task WithDatabase_DefaultConnection_NativeRunnerUsesConfiguredDatabase()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(Xunit.TestContext.Current.CancellationToken);
        var builder = Application.Configure([]);
        builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connectionString
        });
        builder.WithDatabase<TestContext>();
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE native_default (id INTEGER)";
        await command.ExecuteNonQueryAsync(Xunit.TestContext.Current.CancellationToken);
        var processor = scope.ServiceProvider.GetRequiredService<FluentMigrator.IMigrationProcessor>();
        Assert.True(processor.TableExists(null, "native_default"));
    }

    [Fact]
    public async Task WithDatabase_DefaultConnection_RegistersScopedContextAndQueriesSqlite()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Data Source=:memory:"
        });
        builder.WithDatabase<TestContext>();
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TestContext>();

        Assert.Same(context, scope.ServiceProvider.GetRequiredService<TestContext>());
        await context.Database.OpenConnectionAsync(Xunit.TestContext.Current.CancellationToken);
        await context.Database.EnsureCreatedAsync(Xunit.TestContext.Current.CancellationToken);
        context.Entries.Add(new Entry { Name = "example" });
        await context.SaveChangesAsync(Xunit.TestContext.Current.CancellationToken);
        Assert.Equal("example", await context.Entries.Select(entry => entry.Name).SingleAsync(Xunit.TestContext.Current.CancellationToken));

        await using var otherScope = app.NativeApp.Services.CreateAsyncScope();
        Assert.NotSame(context, otherScope.ServiceProvider.GetRequiredService<TestContext>());
    }

    [Fact]
    public async Task WithDatabase_ProviderCallback_DoesNotRequireDefaultConnection()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var builder = Application.Configure([]).WithDatabase<TestContext>(options => options.UseSqlite(connection));
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TestContext>();

        Assert.Same(connection, context.Database.GetDbConnection());
    }

    [Fact]
    public async Task WithDatabase_NonrelationalProvider_QueriesWithoutRegisteringMigrations()
    {
        var builder = Application.Configure([]).WithDatabase<TestContext>(
            options => options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TestContext>();
        context.Entries.Add(new Entry { Name = "nonrelational" });
        await context.SaveChangesAsync(Xunit.TestContext.Current.CancellationToken);
        Assert.Equal("nonrelational", await context.Entries.Select(entry => entry.Name).SingleAsync(Xunit.TestContext.Current.CancellationToken));

        Assert.Null(scope.ServiceProvider.GetService<FluentMigrator.Runner.IMigrationRunner>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void WithDatabase_MissingConnection_ThrowsBeforeRegistration(string? connectionString)
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connectionString
        });
        Assert.Throws<InvalidOperationException>(() => builder.WithDatabase<TestContext>());
        Assert.DoesNotContain(builder.NativeBuilder.Services, service => service.ServiceType == typeof(TestContext));
    }

    [Fact]
    public async Task WithDatabase_CallbackFails_PropagatesOriginalError()
    {
        var error = new InvalidOperationException("configuration failed");
        var builder = Application.Configure([]).WithDatabase<TestContext>(_ => throw error);
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<TestContext>()));
    }

    [Fact]
    public void WithDatabase_DuplicateRegistration_Throws()
    {
        var builder = Application.Configure([]).WithDatabase<TestContext>(options => options.UseSqlite("Data Source=:memory:"));
        Assert.Throws<InvalidOperationException>(() => builder.WithDatabase<TestContext>(options => options.UseSqlite("Data Source=:memory:")));
    }

    [Fact]
    public void WithDatabase_ExistingContextRegistration_Throws()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddDbContext<TestContext>(options => options.UseSqlite("Data Source=:memory:"));
        Assert.Throws<InvalidOperationException>(() => builder.WithDatabase<TestContext>(options => options.UseSqlite("Data Source=:memory:")));
    }

    public sealed class TestContext(DbContextOptions<TestContext> options) : DbContext(options)
    {
        public DbSet<Entry> Entries => Set<Entry>();
    }

    public sealed class Entry
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }
}

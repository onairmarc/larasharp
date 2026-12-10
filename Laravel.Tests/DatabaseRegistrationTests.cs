using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using FluentMigrator;
using FluentMigrator.Runner;
using Laravel.Tests.TestSupport;
using Laravel.Database;
using Xunit;

namespace Laravel.Tests;

public class DatabaseRegistrationTests
{
    [Fact]
    public async Task WithDatabase_MissingParameterSyntax_RejectsAndPoisonsBuilder()
    {
        var builder = Application.Configure([]);

        var error = Assert.Throws<InvalidOperationException>(() => builder.WithDatabase<TestContext>(
            options => options.UseInMemoryDatabase("missing-parameter-syntax"),
            options => options.UseProvider(new MissingParameterSyntaxProvider(), "Data Source=:memory:")));

        Assert.Contains(nameof(IMigrationParameterSyntax), error.Message);
        var buildError = await Assert.ThrowsAsync<InvalidOperationException>(() => builder.BuildAsync());
        Assert.Same(error, buildError.InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithDatabase_MigrationSelectionWithoutProvider_FailsBeforeRegistration(bool selectAssembly)
    {
        var builder = Application.Configure([]);
        var count = builder.NativeBuilder.Services.Count;

        Assert.Throws<InvalidOperationException>(() => builder.WithDatabase<TestContext>(
            options => options.UseInMemoryDatabase("missing-migration-provider"),
            options =>
            {
                if (selectAssembly)
                    options.ScanAssemblyContaining<OwnedCreateItems>();
                else
                    options.AddMigration<OwnedCreateItems>();
            }));

        Assert.Equal(count, builder.NativeBuilder.Services.Count);
    }

    [Fact]
    public async Task WithDatabase_OwnedMigration_AppliesRollsBackAndReapplies()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(Xunit.TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateItems>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();
        await using var command = anchor.CreateCommand();

        await coordinator.MigrateUpAsync(Xunit.TestContext.Current.CancellationToken);
        await coordinator.MigrateUpAsync(Xunit.TestContext.Current.CancellationToken);
        command.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261208001";
        Assert.Equal(1L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_items'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
        command.CommandText = "SELECT \"notnull\" FROM pragma_table_info('owned_items') WHERE name = 'name'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
        command.CommandText = "INSERT INTO owned_items (name) VALUES ('one'), ('two')";
        await command.ExecuteNonQueryAsync(Xunit.TestContext.Current.CancellationToken);
        command.CommandText = "SELECT group_concat(id, ',') FROM owned_items";
        Assert.Equal("1,2", await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));

        await coordinator.RollbackAsync(1, Xunit.TestContext.Current.CancellationToken);
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_items'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migration_identities WHERE version = 20261208001 AND origin = 'application' AND migration_id = 'create-owned-items'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));

        await coordinator.MigrateUpAsync(Xunit.TestContext.Current.CancellationToken);
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_items'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("INSERT INTO migration_identities VALUES (20261208001, 'application', 'other')")]
    [InlineData("INSERT INTO migration_identities VALUES (3, 'application', 'create-owned-items')")]
    public async Task WithDatabase_ConflictingIdentity_RejectsBeforeSchemaChange(string insert)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(Xunit.TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE migration_identities (version INTEGER PRIMARY KEY, origin TEXT NOT NULL, migration_id TEXT NOT NULL); " + insert;
        await command.ExecuteNonQueryAsync(Xunit.TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateItems>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(Xunit.TestContext.Current.CancellationToken));

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_items'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithDatabase_MigrationProvider_UsesMigrationsHistory(bool useDefaultProvider)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(Xunit.TestContext.Current.CancellationToken);
        var builder = Application.Configure([]);
        if (useDefaultProvider)
        {
            builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString
            });
            builder.WithDatabase<TestContext>(configureMigrations: options => options.AddMigration<OwnedCreateItems>());
        }
        else
        {
            builder.WithDatabase<TestContext>(
                options => options.UseSqlite(connectionString),
                options =>
                {
                    options.UseProvider(new SqliteMigrationProvider(), connectionString);
                    options.AddMigration<OwnedCreateItems>();
                });
        }

        await using var app = await builder.BuildAsync();
        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(Xunit.TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT Version FROM migrations";
        Assert.Equal(20261208001L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'VersionInfo'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
        command.CommandText = "SELECT group_concat(name, ',') FROM pragma_table_info('migrations')";
        Assert.Equal("Version,AppliedOn,Description", await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WithDatabase_LegacyHistory_DoesNotAdoptOrConflictWithVersionInfo()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(Xunit.TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE VersionInfo (Version INTEGER NOT NULL); CREATE UNIQUE INDEX UC_Version ON VersionInfo (Version); " +
            "INSERT INTO VersionInfo (Version) VALUES (20261208001)";
        await command.ExecuteNonQueryAsync(Xunit.TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateItems>();
            });
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(Xunit.TestContext.Current.CancellationToken);

        command.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261208001";
        Assert.Equal(1L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM VersionInfo WHERE Version = 20261208001";
        Assert.Equal(1L, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WithDatabase_ExplicitMigrationProvider_UsesItsConnection()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(Xunit.TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE explicit_provider (id INTEGER)";
        await command.ExecuteNonQueryAsync(Xunit.TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<TestContext>(
            options => options.UseSqlite(connectionString),
            options => options.UseProvider(new SqliteMigrationProvider(), connectionString));

        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();

        Assert.True(scope.ServiceProvider.GetRequiredService<IMigrationProcessor>().TableExists(null, "explicit_provider"));
    }

    [Fact]
    public void WithDatabase_MigrationOptions_FreezeAfterCallback()
    {
        MigrationOptions? captured = null;
        var builder = Application.Configure([]);
        builder.WithDatabase<TestContext>(
            options => options.UseInMemoryDatabase("frozen-options"),
            options => captured = options);

        Assert.Throws<InvalidOperationException>(() => captured!.UseProvider(new SqliteMigrationProvider(), "Data Source=:memory:"));
        Assert.Throws<NotImplementedException>(() => captured!.EnableAutomaticDiscovery());
    }

    [Fact]
    public void WithDatabase_AutomaticDiscovery_FailsBeforeRegistration()
    {
        var builder = Application.Configure([]);
        var count = builder.NativeBuilder.Services.Count;

        Assert.Throws<NotImplementedException>(() => builder.WithDatabase<TestContext>(
            options => options.UseInMemoryDatabase("no-discovery"),
            options => options.EnableAutomaticDiscovery()));

        Assert.Equal(count, builder.NativeBuilder.Services.Count);
    }

    [Fact]
    public void WithDatabase_AutomaticDiscoveryWithProvider_FailsBeforeRegistration()
    {
        var builder = Application.Configure([]);
        var count = builder.NativeBuilder.Services.Count;

        Assert.Throws<NotImplementedException>(() => builder.WithDatabase<TestContext>(
            options => options.UseInMemoryDatabase("no-discovery-provider"),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), "Data Source=:memory:");
                options.EnableAutomaticDiscovery();
            }));

        Assert.Equal(count, builder.NativeBuilder.Services.Count);
    }

    [Fact]
    public void WithDatabase_DuplicateMigrationProvider_FailsBeforeRegistration()
    {
        var builder = Application.Configure([]);
        var count = builder.NativeBuilder.Services.Count;

        Assert.Throws<InvalidOperationException>(() => builder.WithDatabase<TestContext>(
            options => options.UseInMemoryDatabase("duplicate-provider"),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), "Data Source=:memory:");
                options.UseProvider(new SqliteMigrationProvider(), "Data Source=:memory:");
            }));

        Assert.Equal(count, builder.NativeBuilder.Services.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void WithDatabase_EmptyMigrationConnection_FailsBeforeRegistration(string connectionString)
    {
        var builder = Application.Configure([]);
        var count = builder.NativeBuilder.Services.Count;

        Assert.Throws<ArgumentException>(() => builder.WithDatabase<TestContext>(
            options => options.UseInMemoryDatabase("empty-connection"),
            options => options.UseProvider(new SqliteMigrationProvider(), connectionString)));

        Assert.Equal(count, builder.NativeBuilder.Services.Count);
    }

    [Fact]
    public async Task WithDatabase_ProviderRegistrationFails_PoisonsBuilder()
    {
        var builder = Application.Configure([]);
        var error = new InvalidOperationException("provider failed");

        var actual = Assert.Throws<InvalidOperationException>(() => builder.WithDatabase<TestContext>(
            options => options.UseInMemoryDatabase("failed-provider"),
            options => options.UseProvider(new FailingMigrationProvider(error), "connection")));

        Assert.Same(error, actual);
        var buildError = await Assert.ThrowsAsync<InvalidOperationException>(() => builder.BuildAsync());
        Assert.Same(error, buildError.InnerException);
    }

    [Fact]
    public async Task WithDatabase_ConfiguredNativeRunner_UsesNumericVersionHistory()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(Xunit.TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<TestContext>(
            options => options.UseSqlite(connectionString));
        NativeMigrationServices.Register(builder.NativeBuilder.Services, connectionString, typeof(NativeMigration));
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
    public sealed class NativeMigration : FluentMigrator.Migration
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

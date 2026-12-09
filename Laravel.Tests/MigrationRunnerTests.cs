using FluentMigrator.Expressions;
using FluentMigrator;
using FluentMigrator.Runner;
using FluentMigrator.Runner.Generators.SQLite;
using FluentMigrator.Runner.Initialization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Laravel.Tests;

public class MigrationRunnerTests
{
    [Fact]
    public async Task MigrateUp_MultipleVersions_OrdersAndRollsBackInReverse()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            runner => runner.AddSQLite().WithGlobalConnectionString(connectionString));
        builder.NativeBuilder.Services.AddSingleton<IMigrationSourceItem>(
            new TestMigrationSource(typeof(SecondMigration), typeof(FirstMigration)));
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();
        runner.MigrateUp();
        runner.MigrateUp();
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT group_concat(value, ',') FROM (SELECT value FROM migration_order ORDER BY rowid)";
        Assert.Equal("up1,up2", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        runner.Rollback(1);
        command.CommandText = "SELECT group_concat(value, ',') FROM (SELECT value FROM migration_order ORDER BY rowid)";
        Assert.Equal("up1,up2,down2", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM VersionInfo WHERE Version = 1";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        runner.Rollback(1);
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'migration_order'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_DuplicateNumericVersions_FailsBeforeMigrationSchemaChanges()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            runner => runner.AddSQLite().WithGlobalConnectionString(connectionString));
        builder.NativeBuilder.Services.AddSingleton<IMigrationSourceItem>(
            new TestMigrationSource(typeof(FirstMigration), typeof(DuplicateMigration)));
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        Assert.ThrowsAny<Exception>(() => scope.ServiceProvider.GetRequiredService<IMigrationRunner>().MigrateUp());
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'migration_order'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MigrateUp_FailedCommand_RespectsNativeTransactionMode(bool transactional)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            runner => runner.AddSQLite().WithGlobalConnectionString(connectionString));
        builder.NativeBuilder.Services.AddSingleton<IMigrationSourceItem>(new TestMigrationSource(typeof(PartialFailureMigration)));
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var runner = (FluentMigrator.Runner.MigrationRunner)scope.ServiceProvider.GetRequiredService<IMigrationRunner>();
        Assert.Throws<Exception>(() => runner.MigrateUp(transactional));
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'partial_native'";
        Assert.Equal(transactional ? 0L : 1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM VersionInfo";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_RepeatAndRollback_UpdatesNativeVersionHistory()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            runner => runner.AddSQLite().WithGlobalConnectionString(connectionString)
                .ScanIn(typeof(DatabaseRegistrationTests.NativeMigration).Assembly).For.Migrations());
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

        runner.MigrateUp();
        runner.MigrateUp();
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM VersionInfo WHERE Version = 20261208001";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        runner.Rollback(1);
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'VersionInfo'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'native_items'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rollback_FailedCommand_RespectsNativeTransactionMode(bool transactional)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            runner => runner.AddSQLite().WithGlobalConnectionString(connectionString));
        builder.NativeBuilder.Services.AddSingleton<IMigrationSourceItem>(new TestMigrationSource(typeof(PartialDownFailureMigration)));
        await using var app = await builder.BuildAsync();
        await using (var scope = app.NativeApp.Services.CreateAsyncScope())
        {
            var runner = (FluentMigrator.Runner.MigrationRunner)scope.ServiceProvider.GetRequiredService<IMigrationRunner>();
            runner.MigrateUp();
            Assert.Throws<Exception>(() => runner.Rollback(1, transactional));
        }

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'partial_down'";
        Assert.Equal(transactional ? 1L : 0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM VersionInfo WHERE Version = 4";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "CREATE TABLE after_disposal (id INTEGER)";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task MigrateUp_DatabaseCommandFails_DoesNotRecordVersion()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE native_items (id INTEGER PRIMARY KEY)";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            runner => runner.AddSQLite().WithGlobalConnectionString(connectionString)
                .ScanIn(typeof(DatabaseRegistrationTests.NativeMigration).Assembly).For.Migrations());
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();

        var error = Assert.Throws<Exception>(() => scope.ServiceProvider.GetRequiredService<IMigrationRunner>().MigrateUp());
        Assert.IsType<SqliteException>(error.InnerException);
        command.CommandText = "SELECT COUNT(*) FROM VersionInfo";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Rollback_DatabaseCommandFails_PreservesVersion()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            runner => runner.AddSQLite().WithGlobalConnectionString(connectionString)
                .ScanIn(typeof(DatabaseRegistrationTests.NativeMigration).Assembly).For.Migrations());
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();
        runner.MigrateUp();
        await using var command = anchor.CreateCommand();
        command.CommandText = "DROP TABLE native_items";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        var error = Assert.Throws<Exception>(() => runner.Rollback(1));
        Assert.IsType<SqliteException>(error.InnerException);
        command.CommandText = "SELECT COUNT(*) FROM VersionInfo WHERE Version = 20261208001";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_CustomGenerator_ExecutesItsSql()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            runner => runner.AddSQLite().WithGlobalConnectionString(connectionString)
                .ScanIn(typeof(DatabaseRegistrationTests.NativeMigration).Assembly).For.Migrations());
        builder.NativeBuilder.Services.Replace(ServiceDescriptor.Scoped<SQLiteGenerator, CustomGenerator>());
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();

        scope.ServiceProvider.GetRequiredService<IMigrationRunner>().MigrateUp();
        Assert.True(Assert.IsType<CustomGenerator>(scope.ServiceProvider.GetRequiredService<SQLiteGenerator>()).Used);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'native_items'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_CustomGeneratorFails_PropagatesWithoutRecordingVersion()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            runner => runner.AddSQLite().WithGlobalConnectionString(connectionString)
                .ScanIn(typeof(DatabaseRegistrationTests.NativeMigration).Assembly).For.Migrations());
        builder.NativeBuilder.Services.Replace(ServiceDescriptor.Scoped<SQLiteGenerator, FailingGenerator>());
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();

        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IMigrationRunner>().MigrateUp());
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'native_items'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM VersionInfo";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    public sealed class FailingGenerator : SQLiteGenerator
    {
        public override string Generate(CreateTableExpression expression) => expression.TableName == "native_items"
            ? throw new InvalidOperationException("Generator failed.")
            : base.Generate(expression);
    }

    public sealed class CustomGenerator : SQLiteGenerator
    {
        public bool Used { get; private set; }

        public override string Generate(CreateTableExpression expression)
        {
            if (expression.TableName == "native_items")
                Used = true;
            return base.Generate(expression);
        }
    }

    private sealed class TestMigrationSource(params Type[] types) : IMigrationSourceItem
    {
        public IEnumerable<Type> MigrationTypeCandidates => types;
    }

    [Migration(1)]
    private sealed class FirstMigration : Migration
    {
        public override void Up()
        {
            Create.Table("migration_order").WithColumn("value").AsString();
            Execute.Sql("INSERT INTO migration_order VALUES ('up1')");
        }
        public override void Down() => Delete.Table("migration_order");
    }

    [Migration(2)]
    private sealed class SecondMigration : Migration
    {
        public override void Up() => Execute.Sql("INSERT INTO migration_order VALUES ('up2')");
        public override void Down() => Execute.Sql("INSERT INTO migration_order VALUES ('down2')");
    }

    [Migration(1)]
    private sealed class DuplicateMigration : Migration
    {
        public override void Up() { }
        public override void Down() { }
    }

    [Migration(3)]
    private sealed class PartialFailureMigration : Migration
    {
        public override void Up()
        {
            Create.Table("partial_native").WithColumn("id").AsInt32();
            Execute.Sql("INSERT INTO missing_native VALUES (1)");
        }
        public override void Down() => Delete.Table("partial_native");
    }

    [Migration(4)]
    private sealed class PartialDownFailureMigration : Migration
    {
        public override void Up() => Create.Table("partial_down").WithColumn("id").AsInt32();
        public override void Down()
        {
            Delete.Table("partial_down");
            Execute.Sql("DROP TABLE missing_native");
        }
    }
}

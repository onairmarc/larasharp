using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class OwnedCreateColumnTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SetExistingRowsTo_UnsupportedSqliteAlter_DoesNotRecordHistory(bool alterTable)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE existing_rows (id INTEGER); INSERT INTO existing_rows VALUES (1)";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                if (alterTable)
                    options.AddMigration<OwnedAlterTableExistingRowsMigration>();
                else
                    options.AddMigration<OwnedCreateColumnExistingRowsMigration>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAsync<FluentMigrator.Exceptions.DatabaseOperationNotSupportedException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('existing_rows') WHERE name = 'name'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CreateTable_QuotedDefault_PreservesValueWithoutExecutingIt()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedQuotedDefaultMigration>();
            });
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "INSERT INTO quoted_default DEFAULT VALUES";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        command.CommandText = "SELECT value FROM quoted_default";
        Assert.Equal("O'Brien'); DROP TABLE quoted_default; --", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnsupportedColumnOperation_Sqlite_DoesNotRecordHistory(bool foreignKey)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE alter_column_test (name TEXT); CREATE TABLE dependent (id INTEGER); CREATE TABLE owners (id INTEGER PRIMARY KEY)";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                if (foreignKey)
                    options.AddMigration<OwnedColumnForeignKeyMigration>();
                else
                    options.AddMigration<OwnedAlterColumnMigration>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAsync<FluentMigrator.Exceptions.DatabaseOperationNotSupportedException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CreateColumn_Sqlite_AddsDefaultAndRollsBack()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateColumnMigration>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "INSERT INTO column_test (id) VALUES (1)";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        command.CommandText = "SELECT name FROM column_test WHERE id = 1";
        Assert.Equal("new", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT active FROM column_test WHERE id = 1";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT note FROM column_test WHERE id = 1";
        Assert.Equal(DBNull.Value, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await coordinator.RollbackAsync(1, TestContext.Current.CancellationToken);
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'column_test'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

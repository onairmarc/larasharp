using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class OwnedRenameTests
{
    [Fact]
    public async Task RenameTable_MissingTable_PropagatesFailureWithoutHistory()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedFailingRenameMigration>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        var error = await Assert.ThrowsAsync<Exception>(() => coordinator.MigrateUpAsync(TestContext.Current.CancellationToken));

        Assert.IsType<SqliteException>(error.InnerException);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RenameColumn_MigrateAndRollback_PreservesOrder()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedRenameColumnMigration>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('rename_columns') WHERE name = 'new_id'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await coordinator.RollbackAsync(1, TestContext.Current.CancellationToken);

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'rename_columns'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RenameTable_MigrateAndRollback_PreservesOrder()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedRenameMigration>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'rename_after'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'rename_before'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await coordinator.RollbackAsync(1, TestContext.Current.CancellationToken);

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('rename_before', 'rename_after')";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class OwnedCreateIndexTests
{
    [Fact]
    public async Task CreateIndex_MigrateAndRollback_PreservesColumnOptions()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateIndexMigration>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM pragma_index_xinfo('items_index') WHERE name = 'second' AND \"desc\" = 1";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM pragma_index_list('indexed_items') WHERE name = 'items_index' AND \"unique\" = 1";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await coordinator.RollbackAsync(1, TestContext.Current.CancellationToken);

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'items_index'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

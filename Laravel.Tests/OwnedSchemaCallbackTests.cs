using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class OwnedSchemaCallbackTests
{
    [Fact]
    public async Task SchemaMigration_UpAndDown_InvokesEachCallbackOnce()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var counts = new OwnedSchemaCallbackCounts();
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedSchemaCallbackMigration>();
            });
        builder.NativeBuilder.Services.AddSingleton(counts);
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, counts.UpCalls);
        Assert.Equal(0, counts.DownCalls);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261209101";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await coordinator.RollbackAsync(1, TestContext.Current.CancellationToken);

        Assert.Equal(1, counts.UpCalls);
        Assert.Equal(1, counts.DownCalls);
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_callback_test'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

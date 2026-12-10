using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class OwnedInvalidSchemaTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateTable_InvalidExpression_DoesNotRecordHistory(bool emptyName)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                if (emptyName)
                    options.AddMigration<OwnedEmptyTableNameMigration>();
                else
                    options.AddMigration<OwnedEmptyTableMigration>();
            });
        await using var app = await builder.BuildAsync();

        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        if (emptyName)
            Assert.IsType<FluentMigrator.Runner.Exceptions.InvalidMigrationException>(error);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_no_columns'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

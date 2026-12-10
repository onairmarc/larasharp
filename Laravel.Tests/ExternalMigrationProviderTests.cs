using FluentMigrator;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class ExternalMigrationProviderTests
{
    [Fact]
    public async Task ExternalProvider_RegistersOneMatchingProcessorAndGenerator_AndExecutesMigration()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new ExternalSqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateItems>();
            });
        await using var app = await builder.BuildAsync();
        await using (var scope = app.NativeApp.Services.CreateAsyncScope())
        {
            var processor = Assert.Single(scope.ServiceProvider.GetServices<IMigrationProcessor>());
            var generator = Assert.Single(scope.ServiceProvider.GetServices<IMigrationGenerator>());
            Assert.Contains("SQLite", processor.GetType().Name, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("SQLite", generator.GetType().Name, StringComparison.OrdinalIgnoreCase);
        }

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var sql = connection.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261208001";
        Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

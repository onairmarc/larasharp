using Laravel.Database;
using Laravel.Tests.TestSupport;
using FluentMigrator.Expressions;
using FluentMigrator.Infrastructure;
using FluentMigrator.Runner;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class OwnedDataOperationsTests
{
    [Fact]
    public async Task DataOperations_InSchema_ForwardSchemaToNativeExpressions()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedDataSchemaMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expressions = context.Expressions.ToArray();
        Assert.Equal("app", Assert.IsType<InsertDataExpression>(expressions[0]).SchemaName);
        Assert.Equal("app", Assert.IsType<UpdateDataExpression>(expressions[1]).SchemaName);
        Assert.Equal("app", Assert.IsType<DeleteDataExpression>(expressions[2]).SchemaName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task DataOperations_Failure_PreservesTransactionAndHistory(int scenario)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                switch (scenario)
                {
                    case 0: options.AddMigration<TransactionalDataFailureMigration>(); break;
                    case 1: options.AddMigration<NontransactionalDataFailureMigration>(); break;
                    case 2: options.AddMigration<CallbackFailureMigration>(); break;
                    case 3: options.AddMigration<MissingScriptMigration>(); break;
                    case 4: options.AddMigration<MissingResourceMigration>(); break;
                    case 5: options.AddMigration<AmbiguousResourceMigration>(); break;
                }
            });
        await using var app = await builder.BuildAsync();

        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        if (scenario == 2)
            Assert.Contains("callback failed", error.ToString());
        if (scenario is 4 or 5)
            Assert.Contains("resource", error.ToString(), StringComparison.OrdinalIgnoreCase);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'data_partial'";
        Assert.Equal(scenario == 1 ? 1L : 0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DataOperations_Sqlite_ApplyNativeExpressionsAndBoundValues()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedDataOperationsMigration>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM data_items";
        Assert.Equal(14L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT value FROM data_items WHERE id = 1";
        Assert.Equal("updated", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT value FROM data_items WHERE id = 4";
        Assert.Equal("dictionary", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT value FROM data_items WHERE id = 7";
        Assert.Equal("value'); DROP TABLE data_items; --", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT value FROM data_items WHERE id = 8";
        Assert.Equal("embedded", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT id, value FROM data_items ORDER BY id";
        var actualRows = new Dictionary<long, string?>();
        await using (var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken))
        {
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
                actualRows.Add(reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetString(1));
        }

        Assert.Equal(new Dictionary<long, string?>
        {
            [1] = "updated",
            [4] = "dictionary",
            [5] = "conditional",
            [6] = "delegated",
            [7] = "value'); DROP TABLE data_items; --",
            [8] = "embedded",
            [9] = "embedded parameter",
            [10] = "script",
            [11] = "sql parameter",
            [12] = "description",
            [13] = "description parameter",
            [14] = "plain script",
            [17] = "callback",
            [18] = null
        }, actualRows);

        command.CommandText = "SELECT COUNT(*) FROM data_temporary";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await coordinator.RollbackAsync(1, TestContext.Current.CancellationToken);

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'data_items'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

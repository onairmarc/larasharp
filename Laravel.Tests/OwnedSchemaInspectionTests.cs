using FluentMigrator.Infrastructure;
using FluentMigrator.Runner;
using FluentMigrator.Runner.Processors.MySql;
using FluentMigrator.Runner.Processors.Postgres;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class OwnedSchemaInspectionTests
{
    [Fact]
    public void SchemaInspection_Exists_QueriesOnlyWhenCalled()
    {
        var query = new RecordingQuerySchema();
        using var services = new ServiceCollection().BuildServiceProvider();
        var context = new MigrationContext(query, services, "");
        var schema = new Laravel.Database.Internal.SchemaOperations(
            new FluentMigrator.Builders.Schema.SchemaExpressionRoot(context));

        var named = schema.Schema("app");
        var sequence = named.Sequence("orders");

        Assert.Empty(query.Schemas);
        Assert.Empty(query.Sequences);
        Assert.True(named.Exists());
        Assert.True(sequence.Exists());
        Assert.Equal(["app"], query.Schemas);
        Assert.Equal([("app", "orders")], query.Sequences);
    }

    [Fact]
    public async Task SchemaInspection_DelegatesNamesAndResultsToQuerySchema()
    {
        var results = new ProviderInspectionResults();
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedProviderInspectionMigration>();
            });
        builder.NativeBuilder.Services.AddSingleton(results);
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var query = new RecordingQuerySchema();
        var context = new MigrationContext(query, services, connectionString);

        migration.GetUpExpressions(context);

        Assert.Equal(["owned_schema"], query.Schemas);
        Assert.Equal([(null, "owned_sequence"), ("owned_schema", "owned_sequence")], query.Sequences);
        Assert.True(results.SchemaExists);
        Assert.False(results.SequenceExists);
        Assert.True(results.NamedSequenceExists);
        Assert.Empty(context.Expressions);
    }

    [Fact]
    public async Task SchemaInspection_PostgresProcessor_PropagatesNativeQueryFailure()
    {
        var results = new ProviderInspectionResults();
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedProviderInspectionMigration>();
            });
        builder.NativeBuilder.Services.AddSingleton(results);
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var postgresServices = new ServiceCollection();
        postgresServices.AddLogging();
        postgresServices.AddFluentMigratorCore().ConfigureRunner(runner =>
            runner.AddPostgres().WithGlobalConnectionString("not a valid connection string"));
        await using var postgres = postgresServices.BuildServiceProvider();
        await using var postgresScope = postgres.CreateAsyncScope();
        var processor = postgresScope.ServiceProvider.GetRequiredService<Postgres15_0Processor>();
        var context = new MigrationContext(processor, services, connectionString);

        var nativeError = Assert.ThrowsAny<Exception>(() => processor.SchemaExists("owned_schema"));
        var ownedError = Assert.ThrowsAny<Exception>(() => migration.GetUpExpressions(context));

        Assert.Equal(nativeError.GetType(), ownedError.GetType());
        Assert.Equal(nativeError.Message, ownedError.Message);
        Assert.False(results.SchemaExists);
        Assert.Empty(context.Expressions);
    }

    [Fact]
    public async Task SchemaInspection_MySqlProcessor_DelegatesSchemaAndSequenceQueries()
    {
        var results = new ProviderInspectionResults();
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedProviderInspectionMigration>();
            });
        builder.NativeBuilder.Services.AddSingleton(results);
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var mysqlServices = new ServiceCollection();
        mysqlServices.AddLogging();
        mysqlServices.AddFluentMigratorCore().ConfigureRunner(runner =>
            runner.AddMySql8().WithGlobalConnectionString("Server=localhost;Database=unused;User ID=unused;Password=unused"));
        await using var mysql = mysqlServices.BuildServiceProvider();
        await using var mysqlScope = mysql.CreateAsyncScope();
        var processor = mysqlScope.ServiceProvider.GetRequiredService<MySql8Processor>();
        var context = new MigrationContext(processor, services, connectionString);

        migration.GetUpExpressions(context);

        Assert.True(results.SchemaExists);
        Assert.False(results.SequenceExists);
        Assert.False(results.NamedSequenceExists);
        Assert.Empty(context.Expressions);
    }

    [Fact]
    public async Task SchemaInspection_MissingSqliteSchema_PropagatesProviderErrorWithoutHistory()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedProviderInspectionFailureMigration>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAsync<SqliteException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SchemaInspection_QueriesExistingDatabaseBeforeQueuedStatements()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE inspection_source (id INTEGER); CREATE INDEX inspection_index ON inspection_source (id)";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var results = new SchemaInspectionResults();
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedSchemaInspectionMigration>();
            });
        builder.NativeBuilder.Services.AddSingleton(results);
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        Assert.True(results.ExistingTable);
        Assert.True(results.ExistingColumn);
        Assert.False(results.MissingColumn);
        Assert.True(results.ExistingIndex);
        Assert.False(results.QueuedTable);
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'inspection_queued'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

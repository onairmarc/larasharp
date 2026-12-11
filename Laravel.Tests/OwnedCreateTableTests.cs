using FluentMigrator.Expressions;
using Laravel.Database.Internal;
using FluentMigrator.Infrastructure;
using FluentMigrator.Runner;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class OwnedCreateTableTests
{
    [Fact]
    public async Task CreateTableForeignKey_Sqlite_AppliesCascade()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateTableForeignKeyMigration>();
            });
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM pragma_foreign_key_list('dependent') WHERE \"table\" = 'owners' AND on_delete = 'CASCADE' AND on_update = 'CASCADE'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CreateTable_IdAndString_UsesIdentityPrimaryKeyAndRequiredString()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<IdAndStringMigration>();
            });
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "INSERT INTO named_items (name) VALUES ('one')";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        command.CommandText = "SELECT id FROM named_items";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT \"notnull\" FROM pragma_table_info('named_items') WHERE name = 'name'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CreateTable_StartingValue_SetsIdentitySeed()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<StartingValueMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.IsType<CreateTableExpression>(Assert.Single(context.Expressions));
        var id = Assert.Single(expression.Columns, column => column.Name == "id");
        Assert.True(id.IsIdentity);
        Assert.Equal(1000, id.AdditionalFeatures[LaravelMigrationAdapter.IdentityStartingValue]);
    }

    [Fact]
    public async Task CreateTable_MigrateAndRollback_AppliesColumnsAndDefault()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateTableMigration>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "INSERT INTO owned_table DEFAULT VALUES";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        command.CommandText = "SELECT name FROM owned_table WHERE id = 1";
        Assert.Equal("unknown", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT amount FROM owned_table WHERE id = 1";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM owned_table WHERE created_at IS NOT NULL";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM pragma_index_list('owned_table') WHERE \"unique\" = 1 AND name = 'uq_owned_table_reference'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await coordinator.RollbackAsync(1, TestContext.Current.CancellationToken);

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_table'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [MigrationVersion(20261210099, "id-and-string")]
    public sealed class IdAndStringMigration : Migration
    {
        public override void Up(MigrationOperations operations) => operations.CreateTable("named_items").Id().String("name");

        public override void Down(MigrationOperations operations) => operations.DropTable("named_items");
    }

    [MigrationVersion(20261210100, "starting-value")]
    public sealed class StartingValueMigration : Migration
    {
        public override void Up(MigrationOperations operations) => operations.CreateTable("seeded_items").Id().StartingValue(1000);

        public override void Down(MigrationOperations operations) => operations.DropTable("seeded_items");
    }
}

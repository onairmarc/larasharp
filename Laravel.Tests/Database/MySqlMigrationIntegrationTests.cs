using System.Runtime.ExceptionServices;
using Laravel.Database.Schemas;
using Laravel.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MySqlConnector;
using Xunit;
using Migration = Laravel.Database.Migrations.Migration;

namespace Laravel.Tests.Database;

public class MySqlMigrationIntegrationTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
{
    [Fact]
    public Task Migration_ApplyRollbackAndRepeat_UsesRealMySqlSchema()
        => WithDatabase(async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlSchemaContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlSchemaContext(options);
            await context.Database.MigrateAsync(token);
            await context.Database.MigrateAsync(token);
            Assert.Single(await context.Database.GetAppliedMigrationsAsync(token));
            var row = new MySqlWidget { Name = "first", Quantity = 4, Other = 5 };
            context.Add(row);
            await context.SaveChangesAsync(token);
            Assert.True(row.Id > 0);

            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                                  SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'widgets'
                                  AND ((column_name = 'id' AND column_type = 'bigint' AND column_key = 'PRI' AND extra = 'auto_increment')
                                    OR (column_name = 'quantity' AND data_type = 'int' AND extra = '')
                                    OR (column_name = 'other' AND data_type = 'bigint' AND extra = '')
                                    OR (column_name IN ('created_at', 'updated_at') AND is_nullable = 'YES' AND column_default IS NULL)
                                    OR (column_name = 'name' AND character_maximum_length = 255 AND is_nullable = 'NO')
                                    OR (column_name = 'parent_id' AND is_nullable = 'YES'))
                                  """;
            Assert.Equal(7L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = """
                                  SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = 'widgets'
                                  AND ((index_name = 'IX_widgets_name' AND non_unique = 0) OR (index_name = 'IX_widgets_quantity' AND non_unique = 1))
                                  """;
            Assert.Equal(2L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = """
                                  SELECT COUNT(*) FROM information_schema.key_column_usage WHERE table_schema = DATABASE()
                                  AND table_name = 'widgets' AND column_name = 'parent_id' AND referenced_table_name = 'parents'
                                  AND referenced_column_name = 'id'
                                  """;
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            await context.GetService<IMigrator>().MigrateAsync("0", token);
            Assert.Empty(await context.Database.GetAppliedMigrationsAsync(token));
            command.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name IN ('widgets', 'parents')";
            Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            await context.Database.MigrateAsync(token);
            Assert.Single(await context.Database.GetAppliedMigrationsAsync(token));
        });

    [Fact]
    public Task Migration_ProviderFailure_PropagatesAndLeavesHistoryUnrecorded()
        => WithDatabase(async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            await Assert.ThrowsAsync<MySqlException>(() => context.Database.MigrateAsync(token));
            Assert.Empty(await context.Database.GetAppliedMigrationsAsync(token));
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'partial'";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        });

    [Fact]
    public Task Migration_Canceled_PropagatesCancellation()
        => WithDatabase(async connectionString =>
        {
            var options = new DbContextOptionsBuilder<MySqlSchemaContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlSchemaContext(options);
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.Database.MigrateAsync(cancellation.Token));
        });

    [Fact]
    public async Task Database_TestFailure_DropsOnlyAllocatedDatabaseAndPreservesFailure()
    {
        string? databaseName = null;
        var expected = new InvalidOperationException("test failure");
        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() => WithDatabase(connectionString =>
        {
            databaseName = new MySqlConnectionStringBuilder(connectionString).Database;

            throw expected;
        }));
        Assert.Same(expected, actual);
        var admin = new MySqlConnectionStringBuilder(server.ConnectionString) { Database = "", Pooling = false };
        await using var connection = new MySqlConnection(admin.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name = @name";
        command.Parameters.AddWithValue("@name", databaseName);
        Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)));
    }

    private async Task WithDatabase(Func<string, Task> test)
    {
        var admin = new MySqlConnectionStringBuilder(server.ConnectionString) { Database = "", Pooling = false };
        var name = $"laravel_test_{Guid.NewGuid():N}";
        await using var connection = new MySqlConnection(admin.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        Exception? failure = null;

        try
        {
            await using var create = connection.CreateCommand();
            create.CommandText = $"CREATE DATABASE `{name}`";
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            var database = new MySqlConnectionStringBuilder(admin.ConnectionString) { Database = name };
            await test(database.ConnectionString);
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        try
        {
            await using var drop = connection.CreateCommand();
            drop.CommandText = $"DROP DATABASE IF EXISTS `{name}`";
            await drop.ExecuteNonQueryAsync(CancellationToken.None);
        }
        catch (Exception cleanup)
        {
            if (failure is not null)
            {
                throw new AggregateException("The test and database cleanup both failed.", failure, cleanup);
            }

            throw;
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}

public sealed class MySqlWidget
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
    public long Other { get; set; }
}

public sealed class MySqlSchemaContext(DbContextOptions<MySqlSchemaContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<MySqlWidget>(entity =>
        {
            entity.ToTable("widgets");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(row => row.Name).HasColumnName("name").HasMaxLength(255);
            entity.Property(row => row.Quantity).HasColumnName("quantity");
            entity.Property(row => row.Other).HasColumnName("other");
        });
    }
}

[DbContext(typeof(MySqlSchemaContext))]
[Migration("20261217000000_MySqlSchema")]
public sealed class MySqlSchemaMigration : Migration
{
    protected override void Up(Schema schema)
    {
        schema.Create("parents", table => table.Id());
        schema.Create("widgets", table =>
        {
            table.Id();
            table.String("name").Unique();
            table.Int("quantity");
            table.Long("other");
            table.Long("parent_id").Nullable();
            table.Timestamps();
        });
        schema.Table("widgets", table =>
        {
            table.Index("IX_widgets_quantity", ["quantity"]);
            table.ForeignKey("FK_widgets_parents", ["parent_id"], "parents", ["id"]);
        });
    }

    public override void Down(Schema schema)
    {
        schema.Drop("widgets");
        schema.Drop("parents");
    }
}

public sealed class MySqlFailureContext(DbContextOptions<MySqlFailureContext> options) : DbContext(options);

[DbContext(typeof(MySqlFailureContext))]
[Migration("20261217000000_MySqlFailure")]
public sealed class MySqlFailureMigration : Microsoft.EntityFrameworkCore.Migrations.Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.CreateTable("partial", table => new { id = table.Column<int>() });
        builder.Sql("INSERT INTO nonexistent_table VALUES (1)");
    }
}

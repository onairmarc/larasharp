using Laravel.Database.Schemas;
using Laravel.ExampleApp;
using Laravel.ExampleApp.Migrations;
using Laravel.ExamplePackage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Migration = Laravel.Database.Migrations.Migration;

namespace Laravel.Tests.Database;

public class ExampleMigrationIntegrationTests
{
    [Fact]
    public async Task MixedMigrations_ApplyAndReverse_PreserveRowsAndShareHistory()
    {
        await using var app = await ExampleApplication.Configure([]).BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var token = TestContext.Current.CancellationToken;
        await connection.OpenAsync(token);
        context.Database.SetDbConnection(connection);
        var migrations = context.Database.GetMigrations().ToArray();
        Assert.Equal(3, migrations.Length);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(migrations[0], token);
        await context.Database.ExecuteSqlRawAsync("INSERT INTO widgets (name, quantity) VALUES ('kept', 42)", token);
        Assert.Equal(migrations.Take(1), await context.Database.GetAppliedMigrationsAsync(token));
        Assert.Equal(migrations.Skip(1), await context.Database.GetPendingMigrationsAsync(token));
        await migrator.MigrateAsync(migrations[1], token);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM pragma_foreign_key_list('widgets') WHERE \"table\" = 'package_notes' AND \"from\" = 'package_note_id'";
        Assert.Equal(1L, (long)(await command.ExecuteScalarAsync(token))!);
        command.CommandText = "SELECT count(*) FROM pragma_index_list('widgets') WHERE name IN ('IX_widgets_name', 'IX_widgets_package_note_id')";
        Assert.Equal(2L, (long)(await command.ExecuteScalarAsync(token))!);
        command.CommandText = "SELECT count(*) FROM pragma_table_info('widgets') WHERE (name = 'id' AND pk = 1) OR (name = 'package_note_id' AND \"notnull\" = 0)";
        Assert.Equal(2L, (long)(await command.ExecuteScalarAsync(token))!);
        await context.Database.MigrateAsync(token);
        Assert.Equal(migrations, await context.Database.GetAppliedMigrationsAsync(token));
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(token));
        await migrator.MigrateAsync(migrations[0], token);
        Assert.Equal(migrations.Take(1), await context.Database.GetAppliedMigrationsAsync(token));
        command.CommandText = "SELECT count(*) FROM pragma_foreign_key_list('widgets')";
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync(token))!);
        command.CommandText = "SELECT count(*) FROM pragma_table_info('widgets') WHERE name IN ('package_note_id', 'description')";
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync(token))!);
        command.CommandText = "SELECT quantity FROM widgets WHERE name = 'kept'";
        Assert.Equal(42L, (long)(await command.ExecuteScalarAsync(token))!);
        await migrator.MigrateAsync("0", token);
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync(token));
    }

    [Fact]
    public async Task MissingTargetTable_ThrowsAndDoesNotRecordMigration()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var token = TestContext.Current.CancellationToken;
        await connection.OpenAsync(token);
        var options = new DbContextOptionsBuilder<MissingTargetContext>().UseSqlite(connection).Options;
        await using var context = new MissingTargetContext(options);
        await context.Database.ExecuteSqlRawAsync("CREATE TABLE missing (id INTEGER PRIMARY KEY, parent_id INTEGER)", token);
        var exception = await Assert.ThrowsAsync<NotSupportedException>(() => context.Database.MigrateAsync(token));
        Assert.Contains("AddForeignKeyOperation", exception.Message);
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync(token));
    }

    [Fact]
    public async Task Migration_CanceledToken_PropagatesCancellation()
    {
        await using var app = await ExampleApplication.Configure([]).BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        context.Database.SetDbConnection(connection);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.Database.MigrateAsync(cancellation.Token));
    }

    [Fact]
    public async Task Migration_ProviderError_PropagatesWithoutHistory()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var token = TestContext.Current.CancellationToken;
        await connection.OpenAsync(token);
        await using var context = new ProviderErrorContext(new DbContextOptionsBuilder<ProviderErrorContext>().UseSqlite(connection).Options);
        await Assert.ThrowsAsync<SqliteException>(() => context.Database.MigrateAsync(token));
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync(token));
    }

    [Fact]
    public async Task Migration_ChangedModel_FailsPendingModelValidation()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var token = TestContext.Current.CancellationToken;
        await connection.OpenAsync(token);
        await using var context = new ChangedModelContext(new DbContextOptionsBuilder<ChangedModelContext>().UseSqlite(connection).Options);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => context.Database.MigrateAsync(token));
        Assert.Contains("PendingModelChangesWarning", exception.Message);
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync(token));
    }

    [Fact]
    public async Task Example_RuntimeAndDesignTime_UseSameSelectedModelsAndApplyMigrationOnce()
    {
        await using var app = await ExampleApplication.Configure([]).BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var runtime = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
        await using var designTime = new ExampleDbContextFactory().CreateDbContext([]);

        foreach (var context in new[] { runtime, designTime })
        {
            Assert.NotNull(context.Model.FindEntityType(typeof(Widget)));
            Assert.NotNull(context.Model.FindEntityType(typeof(PackageNote)));
            var designModel = context.GetService<IDesignTimeModel>().Model;
            Assert.NotNull(designModel.FindEntityType(typeof(Widget)));
            Assert.NotNull(designModel.FindEntityType(typeof(PackageNote)));
        }

        Assert.Equal(runtime.Model.GetEntityTypes().Select(type => type.Name).Order(),
            designTime.Model.GetEntityTypes().Select(type => type.Name).Order());
        Assert.IsAssignableFrom<Microsoft.EntityFrameworkCore.Migrations.Migration>(new CreateExampleTables());

        await using var connection = new SqliteConnection("Data Source=:memory:");
        var cancellationToken = TestContext.Current.CancellationToken;
        await connection.OpenAsync(cancellationToken);
        runtime.Database.SetDbConnection(connection);
        var migrations = runtime.Database.GetMigrations().ToArray();
        Assert.Equal(3, migrations.Length);
        Assert.EndsWith("_CreateExampleTables", migrations[0]);
        await runtime.Database.MigrateAsync(cancellationToken);
        await runtime.Database.MigrateAsync(cancellationToken);
        Assert.Equal(migrations, await runtime.Database.GetAppliedMigrationsAsync(cancellationToken));

        var widget = new Widget { Name = "first", Quantity = 3 };
        var note = new PackageNote { Text = "note" };
        runtime.AddRange(widget, note);
        await runtime.SaveChangesAsync(cancellationToken);
        Assert.True(widget.Id > 0);
        Assert.True(note.Id > 0);
        Assert.Equal(1, await runtime.Set<Widget>().CountAsync(cancellationToken));

        await runtime.GetService<IMigrator>().MigrateAsync("0", cancellationToken);
        Assert.Empty(await runtime.Database.GetAppliedMigrationsAsync(cancellationToken));
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name IN ('widgets', 'package_notes')";
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync(cancellationToken))!);
    }

    [Fact]
    public void IrreversibleMigration_DownThrows()
    {
        var migration = new IrreversibleMigration();
        Assert.Throws<NotSupportedException>(() => migration.Down(new Schema(new MigrationBuilder("Microsoft.EntityFrameworkCore.Sqlite"))));
    }

    private sealed class IrreversibleMigration : Migration
    {
        protected override void Up(Schema schema)
        {
        }
    }
}

public sealed class MissingTargetContext(DbContextOptions<MissingTargetContext> options) : DbContext(options);

[DbContext(typeof(MissingTargetContext))]
[Migration("20261217000000_MissingTarget")]
public sealed class MissingTargetMigration : Microsoft.EntityFrameworkCore.Migrations.Migration
{
    protected override void Up(MigrationBuilder builder)
        => builder.AddForeignKey("FK_missing", "missing", "parent_id", "parents", principalColumn: "id");
}

public sealed class ProviderErrorContext(DbContextOptions<ProviderErrorContext> options) : DbContext(options);

[DbContext(typeof(ProviderErrorContext))]
[Migration("20261217000000_ProviderError")]
public sealed class ProviderErrorMigration : Microsoft.EntityFrameworkCore.Migrations.Migration
{
    protected override void Up(MigrationBuilder builder)
        => builder.Sql("INSERT INTO nonexistent_table VALUES (1)");
}

public sealed class ChangedModelContext(DbContextOptions<ChangedModelContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
        => builder.Entity<ChangedModelRow>().HasKey(row => row.Id);
}

public sealed class ChangedModelRow
{
    public int Id { get; set; }
}

[DbContext(typeof(ChangedModelContext))]
public sealed class ChangedModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
    }
}

[DbContext(typeof(ChangedModelContext))]
[Migration("20261217000000_ChangedModel")]
public sealed class ChangedModelMigration : Microsoft.EntityFrameworkCore.Migrations.Migration
{
    protected override void Up(MigrationBuilder builder)
    {
    }
}
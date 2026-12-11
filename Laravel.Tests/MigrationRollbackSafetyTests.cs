using FluentMigrator;
using Laravel.Database;
using Laravel.Foundation;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Migration = FluentMigrator.Migration;

namespace Laravel.Tests;

public class MigrationRollbackSafetyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rollback_MissingAppliedMigration_PreservesSchemaAndHistory(bool toVersion)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var complete = NativeMigrationServices.Create(connectionString, typeof(FirstMigration), typeof(SecondMigration));
        await complete.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);
        await using var missing = NativeMigrationServices.Create(connectionString, typeof(FirstMigration));
        var coordinator = missing.GetRequiredService<MigrationCoordinator>();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => toVersion
            ? coordinator.RollbackToVersionAsync(0, TestContext.Current.CancellationToken)
            : coordinator.RollbackAsync(1, TestContext.Current.CancellationToken));

        Assert.Contains("2", error.Message);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('safety_first', 'safety_second')";
        Assert.Equal(2L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM VersionInfo";
        Assert.Equal(2L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await using var restored = NativeMigrationServices.Create(connectionString, typeof(FirstMigration), typeof(SecondMigration));
        await restored.GetRequiredService<MigrationCoordinator>().RollbackToVersionAsync(0, TestContext.Current.CancellationToken);
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('safety_first', 'safety_second')";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RollbackCommand_MissingAppliedMigration_PreservesSchemaAndHistoryAndRetries()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var complete = NativeMigrationServices.Create(connectionString, typeof(FirstMigration), typeof(SecondMigration));
        await complete.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);
        var command = new CommandDispatcher(new ApplicationOptions(["migrate:rollback"]), builder =>
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(options => options.UseSqlite(connectionString));
            NativeMigrationServices.Register(builder.NativeBuilder.Services, connectionString, typeof(FirstMigration));
        });

        Assert.NotEqual(0, await command.RunAsync());
        Assert.Contains("2", Assert.IsType<InvalidOperationException>(command.Error).Message);
        await using var sql = anchor.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('safety_first', 'safety_second')";
        Assert.Equal(2L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        sql.CommandText = "SELECT COUNT(*) FROM VersionInfo";
        Assert.Equal(2L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        var retry = Application.RunAsync(["migrate:rollback"], builder =>
        {
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(options => options.UseSqlite(connectionString));
            NativeMigrationServices.Register(builder.NativeBuilder.Services, connectionString, typeof(FirstMigration), typeof(SecondMigration));
        });
        Assert.Equal(0, await retry);
        sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'safety_second'";
        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        sql.CommandText = "SELECT COUNT(*) FROM VersionInfo";
        Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Migration(1)]
    private sealed class FirstMigration : Migration
    {
        public override void Up() => Create.Table("safety_first").WithColumn("id").AsInt64();

        public override void Down() => Delete.Table("safety_first");
    }

    [Migration(2)]
    private sealed class SecondMigration : Migration
    {
        public override void Up() => Create.Table("safety_second").WithColumn("id").AsInt64();

        public override void Down() => Delete.Table("safety_second");
    }
}
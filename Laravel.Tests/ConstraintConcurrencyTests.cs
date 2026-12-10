using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class ConstraintConcurrencyTests
{
    [Fact]
    public async Task MigrateUp_ConcurrentConstraints_KeepDecisionsIsolated()
    {
        var firstConnection = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var secondConnection = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var firstAnchor = new SqliteConnection(firstConnection);
        await using var secondAnchor = new SqliteConnection(secondConnection);
        var cancellation = TestContext.Current.CancellationToken;
        await firstAnchor.OpenAsync(cancellation);
        await secondAnchor.OpenAsync(cancellation);
        var firstBuilder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(firstConnection),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), firstConnection);
                options.AddMigration<CallbackConstraintMigration>();
            });
        var secondBuilder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(secondConnection),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), secondConnection);
                options.AddMigration<RejectedCallbackConstraintMigration>();
            });
        await using var first = await firstBuilder.BuildAsync();
        await using var second = await secondBuilder.BuildAsync();
        using var barrier = new Barrier(2);

        var firstTask = Task.Run(async () =>
        {
            ConstraintConcurrencySupport.Callback.Value = () => Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(15)));
            await first.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(cancellation);
        }, cancellation);
        var secondTask = Task.Run(async () =>
        {
            ConstraintConcurrencySupport.Callback.Value = () => Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(15)));
            await second.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(cancellation);
        }, cancellation);
        await Task.WhenAll(firstTask, secondTask);

        await using var firstCommand = firstAnchor.CreateCommand();
        firstCommand.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'callback_constraint'";
        Assert.Equal(1L, await firstCommand.ExecuteScalarAsync(cancellation));
        await using var secondCommand = secondAnchor.CreateCommand();
        secondCommand.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'rejected_callback'";
        Assert.Equal(0L, await secondCommand.ExecuteScalarAsync(cancellation));
    }

    [Fact]
    public async Task MigrateUp_ReentrantConstraint_PreservesOuterDecision()
    {
        var outerConnection = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var innerConnection = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var outerAnchor = new SqliteConnection(outerConnection);
        await using var innerAnchor = new SqliteConnection(innerConnection);
        await outerAnchor.OpenAsync(TestContext.Current.CancellationToken);
        await innerAnchor.OpenAsync(TestContext.Current.CancellationToken);
        var outerBuilder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(outerConnection),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), outerConnection);
                options.AddMigration<CallbackConstraintMigration>();
            });
        var innerBuilder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(innerConnection),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), innerConnection);
                options.AddMigration<NeverConstraintMigration>();
            });
        await using var outer = await outerBuilder.BuildAsync();
        await using var inner = await innerBuilder.BuildAsync();
        var innerCoordinator = inner.NativeApp.Services.GetRequiredService<MigrationCoordinator>();
        ConstraintConcurrencySupport.Callback.Value = () => innerCoordinator.MigrateUpAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();

        try
        {
            await outer.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            ConstraintConcurrencySupport.Callback.Value = null;
        }

        await using var outerCommand = outerAnchor.CreateCommand();
        outerCommand.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'callback_constraint'";
        Assert.Equal(1L, await outerCommand.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        await using var innerCommand = innerAnchor.CreateCommand();
        innerCommand.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'never_constraint'";
        Assert.Equal(0L, await innerCommand.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

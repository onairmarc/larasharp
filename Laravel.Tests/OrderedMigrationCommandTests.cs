using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Laravel.Tests;

public class OrderedMigrationCommandTests
{
    [Fact]
    public async Task Commands_ApplyAndRollbackApplicationAndPublishedMigrations_InVersionOrderUnderLease()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var probe = new OrderedMigrationProbe();
        var options = new MigrationLockOptions("ordered:migrations", TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1));
        var configuration = new OrderedMigrationConfiguration(connectionString, probe, options);

        Assert.Equal(0, await Application.ConfigureCommands(["migrate"], configuration.Configure).RunAsync());
        Assert.Equal(["application up", "published up"], probe.Calls);
        Assert.True(probe.IdentityChecks > 0);
        Assert.False(probe.Held);
        await using var sql = connection.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM migration_identities WHERE (version = 20261209001 AND origin = 'application') " +
                          "OR (version = 20261209002 AND origin = 'ordered-package')";
        Assert.Equal(2L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        var checksBeforeRollback = probe.IdentityChecks;
        configuration.IncludePendingMigration = true;
        Assert.Equal(0, await Application.ConfigureCommands(["migrate:rollback"], configuration.Configure).RunAsync());
        Assert.True(probe.IdentityChecks > checksBeforeRollback);
        Assert.Equal(0, await Application.ConfigureCommands(["migrate:rollback"], configuration.Configure).RunAsync());
        Assert.Equal(["application up", "published up", "published down", "application down"], probe.Calls);
        Assert.False(probe.Held);
        sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('ordered_application', 'ordered_published')";
        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

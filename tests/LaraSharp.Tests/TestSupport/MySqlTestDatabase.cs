using System.Runtime.ExceptionServices;
using MySqlConnector;
using Xunit;

namespace LaraSharp.Tests.TestSupport;

public static class MySqlTestDatabase
{
    public static async Task RunAsync(MySqlTestServer server, Func<string, Task> test)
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
        catch (Exception error)
        {
            failure = error;
        }

        try
        {
            await using var drop = connection.CreateCommand();
            drop.CommandText = $"DROP DATABASE IF EXISTS `{name}`";
            await drop.ExecuteNonQueryAsync(CancellationToken.None);
        }
        catch (Exception cleanup) when (failure is not null)
        {
            throw new AggregateException("The test and database cleanup both failed.", failure, cleanup);
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
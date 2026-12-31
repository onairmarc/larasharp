using System.Diagnostics;
using MySqlConnector;
using Xunit;

namespace LaraSharp.Tests.TestSupport;

public sealed class MySqlTestServer : IAsyncLifetime
{
    private const string ContainerName = "larasharp-test-mysql";
    private const string LocalConnection = "Server=127.0.0.1;Port=33067;User ID=root;Password=test-only;Pooling=false;Connection Timeout=2";
    private static readonly SemaphoreSlim ContainerLock = new(1, 1);

    public string ConnectionString { get; private set; } = "";

    public async ValueTask InitializeAsync()
    {
        var configured = Environment.GetEnvironmentVariable("LARAVEL_TEST_MYSQL");

        if (!string.IsNullOrWhiteSpace(configured))
        {
            ConnectionString = configured;

            return;
        }

        await ContainerLock.WaitAsync();

        try
        {
            var containers = await Docker("ps", "-a", "--filter", $"name=^{ContainerName}$", "--format", "{{.Names}}");

            if (string.IsNullOrWhiteSpace(containers))
            {
                await Docker("run", "-d", "--name", ContainerName, "-e", "MYSQL_ROOT_PASSWORD=test-only",
                    "-p", "127.0.0.1:33067:3306", "--health-cmd=mysqladmin ping -h localhost -ptest-only",
                    "--health-interval=10s", "--health-timeout=5s", "--health-retries=12", "mysql:8.0");
            }
            else
            {
                var state = await Docker("inspect", "--format", "{{.State.Running}}", ContainerName);

                if (state.Trim() != "true")
                {
                    await Docker("start", ContainerName);
                }
            }
        }
        finally
        {
            ContainerLock.Release();
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));

        while (true)
        {
            try
            {
                await using var connection = new MySqlConnection(LocalConnection);
                await connection.OpenAsync(timeout.Token);
                ConnectionString = LocalConnection;

                return;
            }
            catch (MySqlException) when (!timeout.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), timeout.Token);
            }
        }
    }

    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    private static async Task<string> Docker(params string[] arguments)
    {
        var start = new ProcessStartInfo("docker") { RedirectStandardOutput = true, RedirectStandardError = true };

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to start Docker.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"Docker failed: {await error}");
        }

        return await output;
    }
}
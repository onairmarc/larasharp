using System.Diagnostics;
using Xunit;

namespace LaraSharp.Tests;

public class ServiceRegistryBuildTests
{
    [Fact]
    public async Task Build_UnsupportedServices_ReportsCompilerErrors()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);

        while (root is not null && !File.Exists(Path.Combine(root.FullName, "LaraSharp.sln")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);

        var artifacts = Path.Combine(Path.GetTempPath(), "larasharp-service-build", Guid.NewGuid().ToString("N"));
        var project = Path.Combine(root.FullName, "src", "LaraSharp.ExampleApp", "LaraSharp.ExampleApp.csproj");
        var cancellation = TestContext.Current.CancellationToken;

        var (successCode, successOutput) = await BuildAsync(project, artifacts, false, cancellation);
        Assert.True(successCode == 0, successOutput);

        var (failureCode, failureOutput) = await BuildAsync(project, artifacts, true, cancellation);
        Assert.True(failureCode != 0, failureOutput);
        Assert.Contains(failureOutput.Split('\n'), line =>
            line.Contains("error LARAVEL001", StringComparison.Ordinal) &&
            line.Contains("UnsupportedController<T>", StringComparison.Ordinal));
        Assert.Contains(failureOutput.Split('\n'), line =>
            line.Contains("error LARAVEL001", StringComparison.Ordinal) &&
            line.Contains("InaccessibleController", StringComparison.Ordinal));
    }

    private static async Task<(int ExitCode, string Output)> BuildAsync(
        string project, string artifacts, bool rejectionFixture, CancellationToken cancellation)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add("build");
        start.ArgumentList.Add(project);
        start.ArgumentList.Add("--artifacts-path");
        start.ArgumentList.Add(artifacts);
        start.ArgumentList.Add("--disable-build-servers");
        start.ArgumentList.Add("-p:UseSharedCompilation=false");
        start.ArgumentList.Add($"-p:GeneratorRejectionFixture={rejectionFixture.ToString().ToLowerInvariant()}");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start dotnet build.");
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);

        try
        {
            await process.WaitForExitAsync(timeout.Token);

            return (process.ExitCode, await stdout + await stderr);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
            }

            if (!cancellation.IsCancellationRequested)
            {
                throw new TimeoutException("dotnet build did not complete within two minutes.");
            }

            throw;
        }
    }
}
using System.Diagnostics;
using Xunit;

namespace Laravel.Tests.TestSupport;

[CollectionDefinition("GitHub tool")]
public sealed class GitHubToolCollection : ICollectionFixture<GitHubToolFixture>;

public sealed class GitHubToolFixture : IAsyncLifetime
{
    private string _root = "";
    private string _tool = "";

    public async ValueTask InitializeAsync()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Laravel.sln")))
        {
            root = root.Parent;
        }

        _root = root?.FullName ?? throw new InvalidOperationException("Repository root not found.");
        var project = Path.Combine(_root, "tools", "LaraSharp.Tools", "LaraSharp.Tools.csproj");
        var start = CreateStart();
        start.ArgumentList.Add("build");
        start.ArgumentList.Add(project);
        start.ArgumentList.Add("--disable-build-servers");
        start.ArgumentList.Add("-p:UseSharedCompilation=false");
        var result = await RunAsync(start, CancellationToken.None);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(result.Output);
        }

        _tool = Path.Combine(_root, "tools", "LaraSharp.Tools", "bin", "Debug", "net11.0", "LaraSharp.Tools.dll");
    }

    public async Task<(int ExitCode, string Output)> ExecuteAsync(
        string json, Uri api, CancellationToken cancellation, string? repository = "owner/repo", string? token = "test-secret",
        string command = "triage", string? runId = null, string[]? arguments = null)
    {
        var eventPath = Path.Combine(Path.GetTempPath(), $"larasharp-event-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(eventPath, json, cancellation);
        try
        {
            var start = CreateStart();
            start.ArgumentList.Add(_tool);
            if (command is not ("pr" or "merge" or "release-sync"))
            {
                start.ArgumentList.Add("issue");
            }
            start.ArgumentList.Add(command);
            foreach (var argument in arguments ?? [])
            {
                start.ArgumentList.Add(argument);
            }
            start.Environment["GITHUB_REPOSITORY"] = repository;
            start.Environment["GITHUB_TOKEN"] = token;
            start.Environment["GITHUB_EVENT_PATH"] = command == "release-sync" ? null : eventPath;
            start.Environment["GITHUB_API_URL"] = api.ToString();
            start.Environment["GITHUB_RUN_ID"] = runId;
            return await RunAsync(start, cancellation);
        }
        finally
        {
            File.Delete(eventPath);
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static ProcessStartInfo CreateStart() => new("dotnet")
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false
    };

    private static async Task<(int ExitCode, string Output)> RunAsync(ProcessStartInfo start, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start dotnet.");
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

            throw;
        }
    }
}

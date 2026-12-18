using LaraSharp.Tools;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Octokit;
using Octokit.Internal;

await using var services = new ServiceCollection()
    .AddLogging(builder => builder.AddSimpleConsole())
    .BuildServiceProvider();

var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("LaraSharp.Tools");

var releaseCommand = args is ["release-sync", _, _];
var releaseNumber = 0;
var milestoneNumber = 0;
if (releaseCommand)
{
    var validRelease = int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out releaseNumber) && releaseNumber > 0;
    var validMilestone = int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out milestoneNumber) && milestoneNumber > 0;
    if (!validRelease || !validMilestone)
    {
        logger.LogError("[LaraSharp.Tools] Invalid release sync arguments.");
        return 1;
    }
}

if (!releaseCommand && args is not ["issue", "triage"] and not ["issue", "assignment"] and not ["pr"] and not ["merge"])
{
    logger.LogError("[LaraSharp.Tools] Invalid command.");

    return 1;
}

ToolSettings settings;

try
{
    settings = ToolSettings.FromEnvironment(!releaseCommand);
}
catch (Exception)
{
    logger.LogError("[LaraSharp.Tools] Invalid GitHub configuration.");

    return 1;
}

using var transport = new GuardedGitHubTransport(settings.ApiBaseUri);
var connection = new Connection(new ProductHeaderValue("LaraSharp.Tools"), settings.ApiBaseUri,
    new InMemoryCredentialStore(new Credentials(settings.Token)), transport, new SimpleJsonSerializer());
var github = new GitHubClient(connection);
await using var app = new ServiceCollection()
    .AddLogging(builder => builder.AddSimpleConsole())
    .AddSingleton(settings)
    .AddSingleton(github)
    .AddSingleton<IssueTriage>()
    .AddSingleton<IssueAssignment>()
    .AddSingleton<ClosingIssueReader>()
    .AddSingleton<PullRequestGate>()
    .AddSingleton<MergeQueue>()
    .AddSingleton<ReleaseSync>()
    .BuildServiceProvider();

try
{
    if (releaseCommand)
    {
        return await app.GetRequiredService<ReleaseSync>().RunAsync(releaseNumber, milestoneNumber) ? 0 : 1;
    }
    else if (args is ["merge"])
    {
        return await app.GetRequiredService<MergeQueue>().RunAsync() ? 0 : 1;
    }
    else if (args is ["pr"])
    {
        await app.GetRequiredService<PullRequestGate>().RunAsync();
    }
    else if (args[1] == "triage")
    {
        await app.GetRequiredService<IssueTriage>().RunAsync();
    }
    else
    {
        await app.GetRequiredService<IssueAssignment>().RunAsync();
    }

    return 0;
}
catch (Exception)
{
    return 1;
}

using LaraSharp.Tools;
using System.Globalization;
using LaraSharp.Tools.GitHub;
using LaraSharp.Tools.Issues;
using LaraSharp.Tools.PullRequestGate;
using LaraSharp.Tools.ReleaseSync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Octokit;
using Octokit.Internal;
using IssueAssignment = LaraSharp.Tools.Issues.IssueAssignment;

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

if (!releaseCommand && args is not ["issue", "triage"] and not ["issue", "assignment"] and not ["pr"])
{
    logger.LogError("[LaraSharp.Tools] Invalid command.");

    return 1;
}

ToolSettings settings;

try
{
    settings = ToolSettings.FromEnvironment(!releaseCommand);
}
catch (Exception exception)
{
    logger.LogError("[LaraSharp.Tools] Invalid GitHub configuration. Failure type: {FailureType}.", exception.GetType().Name);

    return 1;
}

var originHandler = new GitHubOriginHandler(settings.ApiBaseUri);
using var transport = new HttpClientAdapter(() => originHandler);
var connection = new Connection(new ProductHeaderValue("LaraSharp.Tools"), settings.ApiBaseUri,
    new InMemoryCredentialStore(new Credentials(settings.Token)), transport, new SimpleJsonSerializer());
var github = new GitHubClient(connection);
await using var app = new ServiceCollection()
    .AddLogging(builder => builder.AddSimpleConsole())
    .AddSingleton(settings)
    .AddSingleton(originHandler)
    .AddSingleton(github)
    .AddSingleton<IssueTriage>()
    .AddSingleton<IssueAssignment>()
    .AddSingleton<ClosingIssueReader>()
    .AddSingleton<PullRequestGate>()
    .AddSingleton<ReleaseSync>()
    .BuildServiceProvider();

try
{
    if (releaseCommand)
    {
        return await app.GetRequiredService<ReleaseSync>().RunAsync(releaseNumber, milestoneNumber) ? 0 : 1;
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
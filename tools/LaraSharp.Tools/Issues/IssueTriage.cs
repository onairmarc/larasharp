using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Octokit;

namespace LaraSharp.Tools;

internal sealed class IssueTriage(ToolSettings settings, GitHubClient client, ILogger<IssueTriage> logger)
{
    private const string Accept = "application/vnd.github+json";

    public async Task RunAsync()
    {
        IssueEvent? issueEvent;

        try
        {
            await using var stream = File.OpenRead(settings.EventPath);
            issueEvent = await JsonSerializer.DeserializeAsync<IssueEvent>(stream);
        }
        catch (Exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to read the issue event.");

            throw;
        }

        if (issueEvent?.Action != "opened" || issueEvent.Issue?.Number is not > 0)
        {
            logger.LogInformation("[LaraSharp.Tools] Issue event ignored.");

            return;
        }

        var number = issueEvent.Issue.Number;
        var operation = "read issue";

        try
        {
            GitHubIssue issue;

            try
            {
                issue = (await client.Connection.Get<GitHubIssue>(
                    ApiUrls.Issue(settings.Owner, settings.Repository, number), new Dictionary<string, string>(), Accept, CancellationToken.None)).Body;
            }
            catch (NotFoundException)
            {
                logger.LogInformation("[LaraSharp.Tools] Issue {IssueNumber} was not found.", number);

                return;
            }

            if (issue?.User?.Login is null)
            {
                throw new InvalidOperationException("Issue author is missing.");
            }

            operation = "read permission";
            var path = $"repos/{Uri.EscapeDataString(settings.Owner)}/{Uri.EscapeDataString(settings.Repository)}/collaborators/{Uri.EscapeDataString(issue.User.Login)}/permission";
            var permission = (await client.Connection.Get<GitHubPermission>(
                new Uri(path, UriKind.Relative), new Dictionary<string, string>(), Accept, CancellationToken.None)).Body;
            var labels = PlatformLabels(issue.Body).ToList();

            if (issue.User.Type != "Bot" && issue.AuthorAssociation is not ("OWNER" or "MEMBER" or "COLLABORATOR") &&
                permission?.Permission is not ("admin" or "write"))
            {
                labels.Add("needs triage");
            }

            foreach (var label in labels)
            {
                operation = "add label";
                await client.Issue.Labels.AddToIssue(settings.Owner, settings.Repository, number, [label]);
            }

            logger.LogInformation("[LaraSharp.Tools] Issue {IssueNumber} triage completed with {LabelCount} labels.", number, labels.Count);
        }
        catch (Exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to {Operation} for issue {IssueNumber}.", operation, number);

            throw;
        }
    }

    private static IEnumerable<string> PlatformLabels(string? body)
    {
        var lines = (body ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var heading = Array.FindIndex(lines, line => line.Trim() == "### Platform");

        if (heading < 0)
        {
            yield break;
        }

        var answer = lines.Skip(heading + 1).FirstOrDefault(line => !string.IsNullOrWhiteSpace(line));

        if (answer is null)
        {
            yield break;
        }

        foreach (var platform in answer.Split(','))
        {
            var label = platform.Trim() switch
            {
                "macOS" => "os: mac",
                "Windows" => "os: windows",
                "Linux" => "os: linux",
                _ => null
            };

            if (label is not null)
            {
                yield return label;
            }
        }
    }

    private sealed class IssueEvent
    {
        [JsonPropertyName("action")]
        public string? Action { get; set; }

        [JsonPropertyName("issue")]
        public EventIssue? Issue { get; set; }
    }

    private sealed class EventIssue
    {
        [JsonPropertyName("number")]
        public int Number { get; set; }
    }
}

internal sealed class GitHubIssue
{

    public int Number { get; set; }
    public string? Body { get; set; }
    public GitHubUser? User { get; set; }
    public string? AuthorAssociation { get; set; }
    public List<GitHubUser> Assignees { get; set; } = [];
    public List<GitHubLabel> Labels { get; set; } = [];
}

internal sealed class GitHubLabel
{

    public string? Name { get; set; }
}

internal sealed class GitHubUser
{

    public string? Login { get; set; }
    public string? Type { get; set; }
}

internal sealed class GitHubPermission
{

    public string? Permission { get; set; }
}
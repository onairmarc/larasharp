using System.Text.Json;
using System.Text.Json.Serialization;
using LaraSharp.Tools.GitHub;
using LaraSharp.Tools.PullRequestGate;
using Microsoft.Extensions.Logging;
using Octokit;
using CommentAuthorAssociation = Octokit.GraphQL.Model.CommentAuthorAssociation;

namespace LaraSharp.Tools.Issues;

internal sealed class IssueTriage(ToolSettings settings, GitHubClient client, ClosingIssueReader graph, ILogger<IssueTriage> logger)
{
    public async Task RunAsync()
    {
        IssueEvent? issueEvent;

        try
        {
            await using var stream = File.OpenRead(settings.EventPath);
            issueEvent = await JsonSerializer.DeserializeAsync<IssueEvent>(stream);
        }
        catch (Exception exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to read the issue event. Failure type: {FailureType}.", exception.GetType().Name);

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
            Issue issue;

            try
            {
                issue = await client.Issue.Get(settings.Owner, settings.Repository, number);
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
            var permission = await client.Repository.Collaborator.ReviewPermission(settings.Owner, settings.Repository, issue.User.Login);
            operation = "read author association";
            var association = await graph.ReadIssueAuthorAssociationAsync(number);
            var labels = PlatformLabels(issue.Body).ToList();

            if (issue.User.Type != AccountType.Bot && association is not (CommentAuthorAssociation.Owner or CommentAuthorAssociation.Member or CommentAuthorAssociation.Collaborator) &&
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
        catch (Exception exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to {Operation} for issue {IssueNumber}. Failure type: {FailureType}; HTTP status: {HttpStatus}.",
                operation, number, exception.GetType().Name, FailureDetails.HttpStatus(exception));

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


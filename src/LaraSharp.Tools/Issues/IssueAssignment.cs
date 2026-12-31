using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using LaraSharp.Tools.GitHub;
using Microsoft.Extensions.Logging;
using Octokit;

namespace LaraSharp.Tools.Issues;

internal sealed partial class IssueAssignment(
    ToolSettings settings,
    GitHubClient client,
    GitHubOriginHandler originHandler,
    ILogger<IssueAssignment> logger)
{
    private const string HelpWanted = "help wanted";
    private const string Claimed = "claimed";

    public async Task RunAsync()
    {
        AssignmentEvent? issueEvent;

        try
        {
            await using var stream = File.OpenRead(settings.EventPath);
            issueEvent = await JsonSerializer.DeserializeAsync<AssignmentEvent>(stream);
        }
        catch (Exception exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to read the issue event. Failure type: {FailureType}.", exception.GetType().Name);

            throw;
        }

        if (issueEvent?.Action != "assigned" || issueEvent.Issue?.Number is not > 0)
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

            if (issue?.Assignees is not { Count: > 0 })
            {
                return;
            }

            var hasClaimed = issue.Labels?.Any(label => label.Name == Claimed) == true;
            operation = "read claims";
            var claims = await ReadClaimsAsync(number);

            if (issue.Labels?.Any(label => label.Name == HelpWanted) == true)
            {
                operation = "remove help wanted label";
                await RemoveLabelAsync(number, HelpWanted);
            }

            if (hasClaimed && claims.Count > 0 && !claims.Any(author => issue.Assignees.Any(assignee => assignee.Login == author)))
            {
                operation = "remove claimed label";
                await RemoveLabelAsync(number, Claimed);
            }
        }
        catch (Exception exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to {Operation} for issue {IssueNumber}. Failure type: {FailureType}; HTTP status: {HttpStatus}.",
                operation, number, exception.GetType().Name, FailureDetails.HttpStatus(exception));

            throw;
        }
    }

    private async Task RemoveLabelAsync(int number, string label)
    {
        try
        {
            await client.Issue.Labels.RemoveFromIssue(settings.Owner, settings.Repository, number, label);
        }
        catch (NotFoundException)
        {
            logger.LogInformation("[LaraSharp.Tools] Label was already absent from issue {IssueNumber}.", number);
        }
    }

    private async Task<List<string>> ReadClaimsAsync(int number)
    {
        using var scope = originHandler.TrackPages();
        var comments = await client.Issue.Comment.GetAllForIssue(settings.Owner, settings.Repository, number, new ApiOptions { PageSize = 100 });
        var claims = new List<string>();

        foreach (var comment in comments)
        {
            if (comment.User?.Login != "github-actions[bot]")
            {
                continue;
            }

            var match = ClaimMarker().Match(comment.Body ?? "");

            if (match.Success && match.Groups[1].Value.Any(digit => digit != '0'))
            {
                claims.Add(match.Groups[2].Value);
            }
        }

        return claims;
    }

    [GeneratedRegex(@"^<!-- pr-gate:claim pr=([0-9]+) author=([A-Za-z0-9-]+) -->(?:\r?\n|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ClaimMarker();

    private sealed class AssignmentEvent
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
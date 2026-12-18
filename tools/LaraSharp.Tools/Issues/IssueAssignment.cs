using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Octokit;

namespace LaraSharp.Tools;

internal sealed partial class IssueAssignment(ToolSettings settings, GitHubClient client, ILogger<IssueAssignment> logger)
{
    private const string Accept = "application/vnd.github+json";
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
        catch (Exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to read the issue event.");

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

            if (issue is null || issue.Assignees.Count == 0)
            {
                return;
            }

            var hasClaimed = issue.Labels.Any(label => label.Name == Claimed);
            operation = "read claims";
            var claims = await ReadClaimsAsync(number);

            if (issue.Labels.Any(label => label.Name == HelpWanted))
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
        catch (Exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to {Operation} for issue {IssueNumber}.", operation, number);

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
        var path = $"repos/{Uri.EscapeDataString(settings.Owner)}/{Uri.EscapeDataString(settings.Repository)}/issues/{number}/comments?per_page=100";
        Uri? next = new(settings.ApiBaseUri, path);
        var visited = new HashSet<Uri>();
        var claims = new List<string>();

        while (next is not null)
        {
            ValidatePage(next, visited);
            var response = await client.Connection.Get<GitHubComment[]>(next, new Dictionary<string, string>(), Accept, CancellationToken.None);

            foreach (var comment in response.Body)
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

            next = NextPage(next, response.HttpResponse.Headers);
        }

        return claims;
    }

    private void ValidatePage(Uri page, HashSet<Uri> visited)
    {
        if (!page.IsAbsoluteUri)
        {
            throw new InvalidOperationException("Invalid GitHub pagination target.");
        }

        var sameHost = string.Equals(page.IdnHost, settings.ApiBaseUri.IdnHost, StringComparison.OrdinalIgnoreCase);
        var sameOrigin = page.Scheme == settings.ApiBaseUri.Scheme && sameHost && page.Port == settings.ApiBaseUri.Port;

        if (!sameOrigin || !string.IsNullOrEmpty(page.UserInfo) || !visited.Add(page))
        {
            throw new InvalidOperationException("Invalid GitHub pagination target.");
        }
    }

    private static Uri? NextPage(Uri current, IReadOnlyDictionary<string, string> headers)
    {
        if (!headers.TryGetValue("Link", out var links))
        {
            return null;
        }

        foreach (Match match in LinkHeader().Matches(links))
        {
            if (match.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("next", StringComparer.Ordinal))
            {
                return new Uri(current, match.Groups[1].Value);
            }
        }

        return null;
    }

    [GeneratedRegex(@"^<!-- pr-gate:claim pr=([0-9]+) author=([A-Za-z0-9-]+) -->(?:\r?\n|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ClaimMarker();

    [GeneratedRegex("<([^>]*)>\\s*;\\s*rel\\s*=\\s*\"?([^\",;]+)\"?", RegexOptions.CultureInvariant)]
    private static partial Regex LinkHeader();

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

    private sealed class GitHubComment
    {

        public GitHubUser? User { get; set; }
        public string? Body { get; set; }
    }
}
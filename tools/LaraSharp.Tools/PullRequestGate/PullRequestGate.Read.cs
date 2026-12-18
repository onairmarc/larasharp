using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Octokit;

namespace LaraSharp.Tools;

internal sealed partial class PullRequestGate
{
    private async Task<ApprovalDecision> FindApprovalAsync(int number, string author, PullEvent pullEvent, bool exempt)
    {
        for (var attempt = 0;; attempt++)
        {
            var links = await closingIssues.ReadAsync(number, CancellationToken.None);
            var (approved, denial, issue, comments) = await CheckLinkedIssuesAsync(links, number, author);

            if (approved is not null)
            {
                return new ApprovalDecision(approved, null, links, issue, comments);
            }

            if (exempt || attempt >= 2 || pullEvent.Action != "opened" && !(pullEvent.Action == "edited" && pullEvent.Changes?.Body is not null))
            {
                return new ApprovalDecision(null, denial, links);
            }

            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }

    private async Task<(ClosingIssue? Approved, string? Denial, Issue? Issue, List<Comment>? Comments)> CheckLinkedIssuesAsync(
        IReadOnlyList<ClosingIssue> links, int number, string author)
    {
        string? denial = null;
        ClosingIssue? approved = null;
        Issue? approvedIssue = null;
        List<Comment>? approvedComments = null;

        foreach (var link in links.Where(link => link.Owner == settings.Owner && link.Repository == settings.Repository))
        {
            Issue? issue;

            try
            {
                issue = await GetAsync<Issue>($"{RepositoryPath}/issues/{link.Number}");
            }
            catch (NotFoundException)
            {
                continue;
            }

            if (issue is null || issue.State is null || issue.Assignees is null || issue.Labels is null)
            {
                throw new InvalidOperationException("Invalid issue response.");
            }

            var comments = await ReadPagesAsync<Comment>($"{RepositoryPath}/issues/{link.Number}/comments?per_page=100");

            if (IsApproved(issue, comments, number, author))
            {
                if (approved is null)
                {
                    approved = link;
                    approvedIssue = issue;
                    approvedComments = comments;
                }
            }

            var others = issue.Assignees.Where(user => user.Login != author && user.Login is not null)
                .Select(user => "@" + user.Login).Distinct(StringComparer.Ordinal).ToArray();

            if (others.Length > 0 && denial is null)
            {
                denial = $"{settings.Repository}#{link.Number} is assigned to {string.Join(" and ", others)},";
            }
        }

        return (approved, approved is null ? denial : null, approvedIssue, approvedComments);
    }

    private static bool IsApproved(Issue issue, List<Comment> comments, int number, string author)
    {
        var claims = comments.Where(comment => comment.User?.Login == "github-actions[bot]")
            .Select(comment => ClaimPattern().Match(comment.Body ?? ""))
            .Where(match => match.Success && int.TryParse(match.Groups[1].Value, out var n) && n > 0)
            .ToList();
        var pullNumber = number.ToString(CultureInfo.InvariantCulture);
        var ownClaim = claims.Any(match => match.Groups[1].Value == pullNumber &&
                                           string.Equals(match.Groups[2].Value, author, StringComparison.OrdinalIgnoreCase));
        var foreignClaim = claims.Any(match => match.Groups[1].Value != pullNumber);
        var assignees = issue.Assignees ?? throw new InvalidOperationException("Invalid issue response.");
        var labels = issue.Labels ?? throw new InvalidOperationException("Invalid issue response.");
        var assigned = assignees.Any(user => user.Login == author);
        var hasLabel = labels.Any(label => label.Name == "help wanted");
        var claimed = labels.Any(label => label.Name == "claimed");
        var unassignedEligible = (hasLabel || claimed && ownClaim) && !foreignClaim;

        return issue.State == "open" && issue.PullRequest is null &&
               (assignees.Count > 0 ? assigned : unassignedEligible);
    }

    private async Task<(List<Comment>, List<Transition>)> ReadHistoryAsync(int number)
    {
        var comments = await ReadPagesAsync<Comment>($"{RepositoryPath}/issues/{number}/comments?per_page=100");
        var events = await ReadPagesAsync<Transition>($"{RepositoryPath}/issues/{number}/events?per_page=100");

        if (events.Any(item => item.Event is "closed" or "reopened" && item.CreatedAt is null) ||
            comments.Any(item => item.User?.Login == "github-actions[bot]" && item.Body?.Contains(Marker, StringComparison.Ordinal) == true && item.CreatedAt is null))
        {
            throw new InvalidOperationException("Invalid gate history.");
        }

        return (comments, events);
    }

    private static bool ClosedByGate(List<Comment> comments, List<Transition> events)
    {
        var latest = events.Where(item => item.Event is "closed" or "reopened").OrderBy(item => item.CreatedAt).LastOrDefault();

        if (latest?.Event != "closed" || latest.Actor?.Login != "github-actions[bot]")
        {
            return false;
        }

        var reopen = events.Where(item => item.Event == "reopened").Select(item => item.CreatedAt).Max();

        return comments.Any(comment => comment.User?.Login == "github-actions[bot]" &&
                                       comment.Body?.Contains(Marker, StringComparison.Ordinal) == true &&
                                       comment.CreatedAt <= latest.CreatedAt && (reopen is null || comment.CreatedAt >= reopen));
    }

    private async Task<T?> GetAsync<T>(string path)
        => (await github.Connection.Get<T>(new Uri(path, UriKind.Relative), new Dictionary<string, string>(), Accept, CancellationToken.None)).Body;

    private async Task<List<T>> ReadPagesAsync<T>(string path)
    {
        Uri? next = new(settings.ApiBaseUri, path);
        var visited = new HashSet<Uri>();
        var results = new List<T>();

        while (next is not null)
        {
            var sameHost = string.Equals(next.IdnHost, settings.ApiBaseUri.IdnHost, StringComparison.OrdinalIgnoreCase);
            var sameOrigin = next.Scheme == settings.ApiBaseUri.Scheme && sameHost && next.Port == settings.ApiBaseUri.Port;

            if (!next.IsAbsoluteUri || !sameOrigin || !string.IsNullOrEmpty(next.UserInfo) || !visited.Add(next))
            {
                throw new InvalidOperationException("Invalid GitHub pagination target.");
            }

            var response = await github.Connection.Get<T[]>(next, new Dictionary<string, string>(), Accept, CancellationToken.None);
            results.AddRange(response.Body ?? throw new InvalidOperationException("Invalid GitHub page."));
            Uri? following = null;

            if (response.HttpResponse.Headers.TryGetValue("Link", out var header))
            {
                foreach (Match match in LinkPattern().Matches(header))
                {
                    if (match.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("next", StringComparer.Ordinal))
                    {
                        following = new Uri(next, match.Groups[1].Value);

                        break;
                    }
                }
            }

            next = following;
        }

        return results;
    }

    [GeneratedRegex(@"^<!-- pr-gate:claim pr=([0-9]+) author=([A-Za-z0-9-]+) -->(?:\r?\n|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ClaimPattern();

    [GeneratedRegex(@"^<!-- pr-gate:claim issue=([A-Za-z0-9_.-]+)#([0-9]+) author=([A-Za-z0-9-]+) -->(?:\r?\n|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ClaimRecordPattern();

    [GeneratedRegex("<([^>]*)>\\s*;\\s*rel\\s*=\\s*\"?([^\",;]+)\"?", RegexOptions.CultureInvariant)]
    private static partial Regex LinkPattern();

    private sealed class PullEvent
    {
        [JsonPropertyName("action")] public string? Action { get; set; }
        [JsonPropertyName("pull_request")] public EventPull? PullRequest { get; set; }
        [JsonPropertyName("changes")] public EventChanges? Changes { get; set; }
    }

    private sealed class EventPull
    {
        [JsonPropertyName("number")] public int Number { get; set; }
    }

    private sealed class EventChanges
    {
        [JsonPropertyName("body")] public JsonElement? Body { get; set; }
    }

    private sealed class Pull
    {
        public string? State { get; set; }
        public bool Merged { get; set; }
        public GitHubUser? User { get; set; }
        public string? AuthorAssociation { get; set; }
        public PullBase? Base { get; set; }
        public List<GitHubLabel>? Labels { get; set; }
    }

    private sealed class IssueMilestone
    {
        public int Number { get; set; }
    }

    private sealed class PullBase
    {
        public string? Ref { get; set; }
    }

    private sealed class ChangedFile
    {
        public string? Filename { get; set; }
        public string? PreviousFilename { get; set; }
    }

    private sealed class Issue
    {
        public string? State { get; set; }
        public object? PullRequest { get; set; }
        public List<GitHubUser>? Assignees { get; set; }
        public List<GitHubLabel>? Labels { get; set; }
        public IssueMilestone? Milestone { get; set; }
    }

    private sealed class Comment
    {
        public long Id { get; set; }
        public GitHubUser? User { get; set; }
        public string? Body { get; set; }
        public DateTimeOffset? CreatedAt { get; set; }
    }

    private sealed class Transition
    {
        public string? Event { get; set; }
        public GitHubUser? Actor { get; set; }
        public GitHubUser? Assignee { get; set; }
        public GitHubUser? Assigner { get; set; }
        public DateTimeOffset? CreatedAt { get; set; }
    }

    private sealed record ClaimRecord(string Repository, int Number, string Author, long CommentId);

    private sealed record IssueClaim(int PullRequestNumber, string Author, long CommentId);

    private sealed record ReleaseSnapshot(ClaimRecord Record, IReadOnlyList<ClosingIssue> Links, Issue? Issue,
        List<IssueClaim> Claims, Transition? Assignment);
}
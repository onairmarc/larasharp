using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Octokit;
using Comment = Octokit.IssueComment;
using Transition = Octokit.IssueEvent;

namespace LaraSharp.Tools.PullRequestGate;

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

    private async Task<(ClosingIssue? Approved, string? Denial, IssueSnapshot? Issue, List<Comment>? Comments)> CheckLinkedIssuesAsync(
        IReadOnlyList<ClosingIssue> links, int number, string author)
    {
        string? denial = null;
        ClosingIssue? approved = null;
        IssueSnapshot? approvedIssue = null;
        List<Comment>? approvedComments = null;

        foreach (var link in links.Where(link => link.Owner == settings.Owner && link.Repository == settings.Repository))
        {
            Octokit.Issue? response;

            try
            {
                response = await github.Issue.Get(settings.Owner, settings.Repository, link.Number);
            }
            catch (NotFoundException)
            {
                continue;
            }

            if (response is null || response.Assignees is null || response.Labels is null)
            {
                throw new InvalidOperationException("Invalid issue response.");
            }

            var issue = new IssueSnapshot(response, response.Assignees.ToList(), response.Labels.Select(label => label.Name).ToList());
            var comments = await ReadCommentsAsync(settings.Repository, link.Number);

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

    private static bool IsApproved(IssueSnapshot issue, List<Comment> comments, int number, string author)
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
        var hasLabel = labels.Contains("help wanted");
        var claimed = labels.Contains("claimed");
        var unassignedEligible = (hasLabel || claimed && ownClaim) && !foreignClaim;

        return issue.Source.State == ItemState.Open && issue.Source.PullRequest is null &&
               (assignees.Count > 0 ? assigned : unassignedEligible);
    }

    private async Task<(List<Comment>, List<Transition>)> ReadHistoryAsync(int number)
    {
        var comments = await ReadCommentsAsync(settings.Repository, number);
        var events = await ReadEventsAsync(settings.Repository, number);

        if (events.Any(item => (item.Event == EventInfoState.Closed || item.Event == EventInfoState.Reopened) && item.CreatedAt == default) ||
            comments.Any(item => item.User?.Login == "github-actions[bot]" && item.Body?.Contains(Marker, StringComparison.Ordinal) == true && item.CreatedAt == default))
        {
            throw new InvalidOperationException("Invalid gate history.");
        }

        return (comments, events);
    }

    private static bool ClosedByGate(List<Comment> comments, List<Transition> events)
    {
        var latest = events.Where(item => item.Event == EventInfoState.Closed || item.Event == EventInfoState.Reopened).OrderBy(item => item.CreatedAt).LastOrDefault();

        if (latest is null || latest.Event != EventInfoState.Closed || latest.Actor?.Login != "github-actions[bot]")
        {
            return false;
        }

        var reopen = events.Where(item => item.Event == EventInfoState.Reopened).Select(item => (DateTimeOffset?)item.CreatedAt).Max();

        return comments.Any(comment => comment.User?.Login == "github-actions[bot]" &&
                                       comment.Body?.Contains(Marker, StringComparison.Ordinal) == true &&
                                       comment.CreatedAt <= latest.CreatedAt && (reopen is null || comment.CreatedAt >= reopen));
    }

    private async Task<List<Comment>> ReadCommentsAsync(string repository, int number)
    {
        using var scope = originHandler.TrackPages();

        return (await github.Issue.Comment.GetAllForIssue(settings.Owner, repository, number, new ApiOptions { PageSize = 100 })).ToList();
    }

    private async Task<List<Transition>> ReadEventsAsync(string repository, int number)
    {
        using var scope = originHandler.TrackPages();

        return (await github.Issue.Events.GetAllForIssue(settings.Owner, repository, number, new ApiOptions { PageSize = 100 })).ToList();
    }

    [GeneratedRegex(@"^<!-- pr-gate:claim pr=([0-9]+) author=([A-Za-z0-9-]+) -->(?:\r?\n|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ClaimPattern();

    [GeneratedRegex(@"^<!-- pr-gate:claim issue=([A-Za-z0-9_.-]+)#([0-9]+) author=([A-Za-z0-9-]+) -->(?:\r?\n|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ClaimRecordPattern();

    private sealed class PullEvent
    {
        [JsonPropertyName("action")]
        public string? Action { get; set; }

        [JsonPropertyName("pull_request")]
        public EventPull? PullRequest { get; set; }

        [JsonPropertyName("changes")]
        public EventChanges? Changes { get; set; }
    }

    private sealed class EventPull
    {
        [JsonPropertyName("number")]
        public int Number { get; set; }
    }

    private sealed class EventChanges
    {
        [JsonPropertyName("body")]
        public JsonElement? Body { get; set; }
    }

    private sealed record IssueSnapshot(Octokit.Issue Source, List<User> Assignees, List<string> Labels);

    private sealed record ClaimRecord(string Repository, int Number, string Author, long CommentId);

    private sealed record IssueClaim(int PullRequestNumber, string Author, long CommentId);

    private sealed record ReleaseSnapshot(
        ClaimRecord Record,
        IReadOnlyList<ClosingIssue> Links,
        IssueSnapshot? Issue,
        List<IssueClaim> Claims,
        Transition? Assignment);
}
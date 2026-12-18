using System.Globalization;
using Octokit;

namespace LaraSharp.Tools;

internal sealed partial class PullRequestGate
{
    private List<ReleaseChange> PlanRelease(ReleaseSnapshot? snapshot, string state, string baseRef, ApprovalDecision? decision, int number)
    {
        var changes = new List<ReleaseChange>();

        if (snapshot is null)
        {
            return changes;
        }

        var record = snapshot.Record;
        var linked = snapshot.Links.Any(link => link.Owner == settings.Owner && link.Repository == record.Repository && link.Number == record.Number);
        var approved = decision?.Approved;

        if (state == "open" && baseRef == "main" && linked &&
            (decision is null || approved?.Repository == record.Repository && approved.Number == record.Number))
        {
            return changes;
        }

        var issue = snapshot.Issue;

        if (issue is not null)
        {
            PlanIssueRelease(changes, snapshot, issue, number);
        }

        if (record.CommentId != 0)
        {
            changes.Add(new ReleaseChange(ReleaseKind.DeleteRecord, record.CommentId));
        }

        return changes;
    }

    private static void PlanIssueRelease(List<ReleaseChange> changes, ReleaseSnapshot snapshot, Issue issue, int number)
    {
        foreach (var claim in snapshot.Claims.Where(claim => claim.PullRequestNumber == number && claim.CommentId != 0))
        {
            changes.Add(new ReleaseChange(ReleaseKind.DeleteClaim, claim.CommentId));
        }

        var assignees = issue.Assignees!;
        var labels = issue.Labels!;
        var remaining = snapshot.Claims.Where(claim => claim.PullRequestNumber != number).ToList();
        var remainingClaim = remaining.Any(claim => assignees.Any(user => user.Login == claim.Author)) ||
                             assignees.Count == 0 && remaining.Count != 0;
        var claimed = labels.Any(label => label.Name == "claimed");
        var helpWanted = labels.Any(label => label.Name == "help wanted");
        var assigner = snapshot.Assignment?.Assigner?.Login ?? "";
        var assigned = snapshot.Assignment?.Event == "assigned";
        var botReleasedAssignment = !assigned && assigner == "github-actions[bot]";
        var canRestore = issue.State == "open" && assignees.Count == 0 && !remainingClaim && !helpWanted;

        if (canRestore && (claimed && assigner == "" || botReleasedAssignment))
        {
            changes.Add(new ReleaseChange(ReleaseKind.AddHelpWanted));
        }

        if (claimed && !remainingClaim)
        {
            changes.Add(new ReleaseChange(ReleaseKind.RemoveClaimed));
        }

        if (remainingClaim || assignees.Any(user => user.Login != snapshot.Record.Author) ||
            !assigned || assigner != "github-actions[bot]")
        {
            return;
        }

        changes.Add(new ReleaseChange(ReleaseKind.RemoveAssignee));

        if (issue.State == "open" && assignees.All(user => user.Login == snapshot.Record.Author))
        {
            changes.Add(new ReleaseChange(ReleaseKind.AddHelpWanted));
        }
    }

    private async Task ApplyReleaseAsync(List<ReleaseChange> changes, ReleaseSnapshot? snapshot, Action<string> setOperation)
    {
        if (snapshot is null)
        {
            return;
        }

        var record = snapshot.Record;

        foreach (var change in changes)
        {
            setOperation(change.Kind switch
            {
                ReleaseKind.DeleteClaim => "delete issue claim",
                ReleaseKind.DeleteRecord => "delete pull request claim record",
                ReleaseKind.AddHelpWanted => "restore help wanted label",
                ReleaseKind.RemoveClaimed => "remove claimed label",
                _ => "remove issue assignee"
            });

            try
            {
                switch (change.Kind)
                {
                    case ReleaseKind.DeleteClaim:
                        await github.Issue.Comment.Delete(settings.Owner, record.Repository, change.CommentId);

                        break;
                    case ReleaseKind.DeleteRecord:
                        await github.Issue.Comment.Delete(settings.Owner, settings.Repository, change.CommentId);

                        break;
                    case ReleaseKind.AddHelpWanted:
                        await github.Issue.Labels.AddToIssue(settings.Owner, record.Repository, record.Number, ["help wanted"]);

                        break;
                    case ReleaseKind.RemoveClaimed:
                        await github.Issue.Labels.RemoveFromIssue(settings.Owner, record.Repository, record.Number, "claimed");

                        break;
                    case ReleaseKind.RemoveAssignee:
                        await github.Issue.Assignee.RemoveAssignees(settings.Owner, record.Repository, record.Number, new AssigneesUpdate([record.Author]));

                        break;
                }
            }
            catch (NotFoundException) when (change.Kind != ReleaseKind.AddHelpWanted)
            {
            }
        }
    }

    private async Task<ReleaseSnapshot?> CollectReleaseAsync(int number, Action<string> setOperation)
    {
        setOperation("read pull request claim record");
        var comments = await ReadPagesAsync<Comment>($"{RepositoryPath}/issues/{number}/comments?per_page=100");
        var record = comments.Where(comment => comment.User?.Login == "github-actions[bot]")
            .Select(comment => (Comment: comment, Match: ClaimRecordPattern().Match(comment.Body ?? "")))
            .Where(item => item.Match.Success && int.TryParse(item.Match.Groups[2].Value, out var issueNumber) && issueNumber > 0)
            .OrderByDescending(item => item.Comment.Id)
            .Select(item => new ClaimRecord(item.Match.Groups[1].Value, int.Parse(item.Match.Groups[2].Value, CultureInfo.InvariantCulture),
                item.Match.Groups[3].Value, item.Comment.Id))
            .FirstOrDefault();

        if (record is null)
        {
            return null;
        }

        setOperation("read release linked issues");
        var links = await closingIssues.ReadAsync(number, CancellationToken.None);
        var issuePath = $"repos/{Uri.EscapeDataString(settings.Owner)}/{Uri.EscapeDataString(record.Repository)}/issues/{record.Number}";
        setOperation("read release issue");
        Issue? issue;

        try
        {
            issue = await GetAsync<Issue>(issuePath);
        }
        catch (NotFoundException)
        {
            return new ReleaseSnapshot(record, links, null, [], null);
        }

        if (issue?.State is null || issue.Assignees is null || issue.Labels is null)
        {
            throw new InvalidOperationException("Invalid issue response.");
        }

        setOperation("read release claims");
        var claimComments = await ReadPagesAsync<Comment>($"{issuePath}/comments?per_page=100");
        var claims = claimComments.Where(comment => comment.User?.Login == "github-actions[bot]")
            .Select(comment => (Comment: comment, Match: ClaimPattern().Match(comment.Body ?? "")))
            .Where(item => item.Match.Success && int.TryParse(item.Match.Groups[1].Value, out var pullNumber) && pullNumber > 0)
            .Select(item => new IssueClaim(int.Parse(item.Match.Groups[1].Value, CultureInfo.InvariantCulture),
                item.Match.Groups[2].Value, item.Comment.Id)).ToList();
        Transition? assignment = null;

        if (!issue.Assignees.Any(user => user.Login != record.Author))
        {
            setOperation("read release assignment events");
            var events = await ReadPagesAsync<Transition>($"{issuePath}/events?per_page=100");
            var relevant = events.Where(item => item.Event is "assigned" or "unassigned" && item.Assignee?.Login == record.Author).ToList();

            if (relevant.Any(item => item.CreatedAt is null))
            {
                throw new InvalidOperationException("Invalid assignment history.");
            }

            assignment = relevant
                .OrderByDescending(item => item.CreatedAt).FirstOrDefault();
        }

        return new ReleaseSnapshot(record, links, issue, claims, assignment);
    }

    private enum ReleaseKind { DeleteClaim, DeleteRecord, AddHelpWanted, RemoveClaimed, RemoveAssignee }

    private sealed record ReleaseChange(ReleaseKind Kind, long CommentId = 0);
}
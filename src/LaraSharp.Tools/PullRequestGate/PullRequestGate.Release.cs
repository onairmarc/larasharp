using System.Globalization;
using Octokit;
using Transition = Octokit.IssueEvent;

namespace LaraSharp.Tools.PullRequestGate;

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

    private static void PlanIssueRelease(List<ReleaseChange> changes, ReleaseSnapshot snapshot, IssueSnapshot issue, int number)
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
        var claimed = labels.Contains("claimed");
        var helpWanted = labels.Contains("help wanted");
        var assigner = snapshot.Assignment?.Assigner?.Login ?? "";
        var assigned = snapshot.Assignment?.Event == EventInfoState.Assigned;
        var botReleasedAssignment = !assigned && assigner == "github-actions[bot]";
        var canRestore = issue.Source.State == ItemState.Open && assignees.Count == 0 && !remainingClaim && !helpWanted;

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

        if (issue.Source.State == ItemState.Open && assignees.All(user => user.Login == snapshot.Record.Author))
        {
            changes.Add(new ReleaseChange(ReleaseKind.AddHelpWanted));
        }
    }

    private async Task ApplyReleaseAsync(List<ReleaseChange> changes, ReleaseSnapshot? snapshot, int number, Action<string> setOperation)
    {
        if (snapshot is null)
        {
            return;
        }

        var record = snapshot.Record;

        foreach (var change in changes)
        {
            if (change.Kind == ReleaseKind.DeleteRecord)
            {
                setOperation("remove claimed pull request label");

                try
                {
                    await github.Issue.Labels.RemoveFromIssue(settings.Owner, settings.Repository, number, "claimed");
                }
                catch (NotFoundException)
                {
                }
            }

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
        var comments = await ReadCommentsAsync(settings.Repository, number);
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
        setOperation("read release issue");
        Issue? response;

        try
        {
            response = await github.Issue.Get(settings.Owner, record.Repository, record.Number);
        }
        catch (NotFoundException)
        {
            return new ReleaseSnapshot(record, links, null, [], null);
        }

        if (response is null || response.Assignees is null || response.Labels is null)
        {
            throw new InvalidOperationException("Invalid issue response.");
        }

        var issue = new IssueSnapshot(response, response.Assignees.ToList(), response.Labels.Select(label => label.Name).ToList());
        setOperation("read release claims");
        var claimComments = await ReadCommentsAsync(record.Repository, record.Number);
        var claims = claimComments.Where(comment => comment.User?.Login == "github-actions[bot]")
            .Select(comment => (Comment: comment, Match: ClaimPattern().Match(comment.Body ?? "")))
            .Where(item => item.Match.Success && int.TryParse(item.Match.Groups[1].Value, out var pullNumber) && pullNumber > 0)
            .Select(item => new IssueClaim(int.Parse(item.Match.Groups[1].Value, CultureInfo.InvariantCulture),
                item.Match.Groups[2].Value, item.Comment.Id)).ToList();
        Transition? assignment = null;

        if (!issue.Assignees.Any(user => user.Login != record.Author))
        {
            setOperation("read release assignment events");
            var events = await ReadEventsAsync(record.Repository, record.Number);
            var relevant = events.Where(item => (item.Event == EventInfoState.Assigned || item.Event == EventInfoState.Unassigned) &&
                                                item.Assignee?.Login == record.Author).ToList();

            if (relevant.Any(item => item.CreatedAt == default))
            {
                throw new InvalidOperationException("Invalid assignment history.");
            }

            assignment = relevant
                .OrderByDescending(item => item.CreatedAt).FirstOrDefault();
        }

        return new ReleaseSnapshot(record, links, issue, claims, assignment);
    }

    private enum ReleaseKind
    {
        DeleteClaim,
        DeleteRecord,
        AddHelpWanted,
        RemoveClaimed,
        RemoveAssignee
    }

    private sealed record ReleaseChange(ReleaseKind Kind, long CommentId = 0);
}
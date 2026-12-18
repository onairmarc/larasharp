using Octokit;

namespace LaraSharp.Tools;

internal sealed partial class PullRequestGate
{
    private static ApprovalDecision? ProjectReleasedIssue(ApprovalDecision? decision, ReleaseSnapshot? release,
        List<ReleaseChange> changes)
    {
        if (changes.Count == 0 || release is null || decision?.Approved is not { } target)
        {
            return decision;
        }

        if (target.Repository != release.Record.Repository || target.Number != release.Record.Number ||
            decision.Issue is not { } issue || decision.Comments is not { } comments)
        {
            return decision;
        }

        var labels = issue.Labels!.ToList();
        var assignees = issue.Assignees!.ToList();

        foreach (var change in changes)
        {
            if (change.Kind == ReleaseKind.RemoveClaimed)
            {
                labels.RemoveAll(label => label.Name == "claimed");
            }

            if (change.Kind == ReleaseKind.AddHelpWanted && labels.All(label => label.Name != "help wanted"))
            {
                labels.Add(new GitHubLabel { Name = "help wanted" });
            }

            if (change.Kind == ReleaseKind.RemoveAssignee)
            {
                assignees.RemoveAll(user => user.Login == release.Record.Author);
            }
        }

        var projected = new Issue { State = issue.State, PullRequest = issue.PullRequest, Labels = labels, Assignees = assignees, Milestone = issue.Milestone };
        var remaining = comments.Where(comment => !changes.Any(change => change.Kind == ReleaseKind.DeleteClaim && change.CommentId == comment.Id)).ToList();

        return decision with { Issue = projected, Comments = remaining };
    }

    private async Task<ClaimPlan?> CollectClaimAsync(Pull pull, ApprovalDecision? decision, ClaimRecord? record,
        int number, Action<string> setOperation)
    {
        if (decision?.Approved is not { } target || decision.Issue is not { } issue || decision.Comments is not { } comments)
        {
            return null;
        }

        if (record is not null && (record.Repository != target.Repository || record.Number != target.Number))
        {
            return null;
        }

        setOperation("read claimed label");
        var labelExists = true;

        try
        {
            await github.Issue.Labels.Get(settings.Owner, settings.Repository, "claimed");
        }
        catch (NotFoundException)
        {
            labelExists = false;
        }

        var hasClaim = comments.Any(comment => comment.User?.Login == "github-actions[bot]" &&
                                               ClaimPattern().Match(comment.Body ?? "") is { Success: true } match &&
                                               int.TryParse(match.Groups[1].Value, out var claimNumber) && claimNumber == number);

        return new ClaimPlan(target, issue, record is not null, hasClaim, labelExists,
            pull.Labels?.Any(label => label.Name == "claimed") == true);
    }

    private async Task ApplyClaimAsync(ClaimPlan? plan, int number, string author, Action<string> setOperation)
    {
        if (plan is null)
        {
            return;
        }

        var target = plan.Target;

        if (!plan.HasRecord)
        {
            setOperation("create pull request claim record");
            await github.Issue.Comment.Create(settings.Owner, settings.Repository, number,
                $"<!-- pr-gate:claim issue={target.Repository}#{target.Number} author={author} -->\n\nThis pull request claims issue #{target.Number}.");
        }

        if (!plan.HasClaim)
        {
            setOperation("create issue claim");
            await github.Issue.Comment.Create(settings.Owner, target.Repository, target.Number,
                $"<!-- pr-gate:claim pr={number} author={author} -->\n\nIssue claimed by @{author} in PR #{number}.");
        }

        if (!plan.LabelExists)
        {
            setOperation("create claimed label");
            await github.Issue.Labels.Create(settings.Owner, settings.Repository,
                new NewLabel("claimed", "0e8a16") { Description = "A pull request has claimed this issue" });
        }

        if (!plan.Issue.Assignees!.Any(user => user.Login == author))
        {
            setOperation("assign issue");
            await github.Issue.Assignee.AddAssignees(settings.Owner, target.Repository, target.Number, new AssigneesUpdate([author]));
        }

        if (!plan.Issue.Labels!.Any(label => label.Name == "claimed"))
        {
            setOperation("add claimed issue label");
            await github.Issue.Labels.AddToIssue(settings.Owner, target.Repository, target.Number, ["claimed"]);
        }

        if (plan.Issue.Labels!.Any(label => label.Name == "help wanted"))
        {
            setOperation("remove help wanted label");

            try
            {
                await github.Issue.Labels.RemoveFromIssue(settings.Owner, target.Repository, target.Number, "help wanted");
            }
            catch (NotFoundException)
            {
            }
        }

        if (!plan.PullHasLabel)
        {
            setOperation("add claimed pull request label");
            await github.Issue.Labels.AddToIssue(settings.Owner, settings.Repository, number, ["claimed"]);
        }
    }

    private sealed record ClaimPlan(ClosingIssue Target, Issue Issue, bool HasRecord, bool HasClaim, bool LabelExists, bool PullHasLabel);
}
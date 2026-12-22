using Octokit;

namespace LaraSharp.Tools.PullRequestGate;

internal sealed partial class PullRequestGate
{
    private async Task<MilestonePlan?> CollectMilestoneAsync(ClaimPlan? claim, ReleaseSnapshot? release, int number, Action<string> setOperation)
    {
        var record = release?.Record;
        var issueNumber = claim?.Target.Number ?? record?.Number;
        var repository = claim?.Target.Repository ?? record?.Repository;
        var issue = claim?.Issue ?? release?.Issue;

        if (repository != settings.Repository || issueNumber is null || issue?.Source.Milestone?.Number is not > 0)
        {
            return null;
        }

        setOperation("read pull request milestone");
        Issue? pullIssue;

        try
        {
            pullIssue = await github.Issue.Get(settings.Owner, settings.Repository, number);
        }
        catch (NotFoundException)
        {
            pullIssue = null;
        }

        return new MilestonePlan(issueNumber.Value, issue.Source.Milestone.Number, pullIssue?.Milestone?.Number);
    }

    private async Task ApplyMilestoneAsync(MilestonePlan? plan, int number, Action<string> setOperation)
    {
        if (plan is null)
        {
            return;
        }

        if (plan.PullMilestone != plan.Milestone)
        {
            setOperation("set pull request milestone");
            await github.Issue.Update(settings.Owner, settings.Repository, number, new IssueUpdate { Milestone = plan.Milestone });
        }

        setOperation("remove issue milestone");

        for (var attempt = 0;; attempt++)
        {
            try
            {
                await github.Issue.Update(settings.Owner, settings.Repository, plan.IssueNumber, new IssueUpdate { Milestone = null });

                return;
            }
            catch (NotFoundException)
            {
                return;
            }
            catch (Exception) when (attempt < 2)
            {
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        }
    }

    private sealed record MilestonePlan(int IssueNumber, int Milestone, int? PullMilestone);
}

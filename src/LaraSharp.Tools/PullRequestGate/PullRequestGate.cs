using System.Text.Json;
using LaraSharp.Tools.GitHub;
using Microsoft.Extensions.Logging;
using Octokit;
using CommentAuthorAssociation = Octokit.GraphQL.Model.CommentAuthorAssociation;
using Comment = Octokit.IssueComment;

namespace LaraSharp.Tools.PullRequestGate;

internal sealed partial class PullRequestGate(
    ToolSettings settings,
    GitHubClient github,
    ClosingIssueReader closingIssues,
    GitHubOriginHandler originHandler,
    ILogger<PullRequestGate> logger)
{
    private const string Marker = "<!-- pr-gate:closed -->";

    public async Task RunAsync()
    {
        PullEvent? pullEvent;

        try
        {
            await using var stream = File.OpenRead(settings.EventPath);
            pullEvent = await JsonSerializer.DeserializeAsync<PullEvent>(stream);
        }
        catch (Exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to read the pull request event.");

            throw;
        }

        if (pullEvent?.PullRequest?.Number is not > 0)
        {
            return;
        }

        var number = pullEvent.PullRequest.Number;
        var operation = "read pull request";

        try
        {
            await ProcessAsync();
        }
        catch (Exception exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to {Operation} for pull request {PullRequestNumber}. Failure type: {FailureType}; HTTP status: {HttpStatus}.",
                operation, number, exception.GetType().Name, FailureDetails.HttpStatus(exception));

            throw;
        }

        return;

        async Task ProcessAsync()
        {
            PullRequest? pull;

            try
            {
                pull = await github.PullRequest.Get(settings.Owner, settings.Repository, number);
            }
            catch (NotFoundException)
            {
                return;
            }

            if (pull?.User?.Login is null || pull.Base?.Ref is null ||
                (pull.State != ItemState.Open && pull.State != ItemState.Closed))
            {
                throw new InvalidOperationException("Invalid pull request response.");
            }

            if (pull.Merged)
            {
                var mergedRelease = await CollectReleaseAsync(number, value => operation = value);
                await ApplyReleaseAsync(PlanRelease(mergedRelease, "closed", pull.Base.Ref, null, number), mergedRelease, number, value => operation = value);

                return;
            }

            var release = await CollectReleaseAsync(number, value => operation = value);
            await PlanAndApplyAsync(pull, pullEvent, number, release, value => operation = value);
        }
    }

    private async Task PlanAndApplyAsync(PullRequest pull, PullEvent pullEvent, int number, ReleaseSnapshot? release, Action<string> setOperation)
    {
        var user = pull.User ?? throw new InvalidOperationException("Invalid pull request response.");
        var state = pull.State == ItemState.Open ? "open" : "closed";
        var baseRef = pull.Base?.Ref ?? throw new InvalidOperationException("Invalid pull request response.");
        setOperation("read author association");
        var association = await closingIssues.ReadPullAuthorAssociationAsync(number);
        var bypass = user.Type == AccountType.Bot || association is CommentAuthorAssociation.Owner or CommentAuthorAssociation.Member or CommentAuthorAssociation.Collaborator;
        var plan = bypass
            ? await PlanBypassAsync(pull, release, number, setOperation)
            : await PlanGateAsync(pull, pullEvent, number, setOperation);

        var before = PlanRelease(release, state, baseRef, bypass ? plan.Approval : null, number);
        var afterState = plan.Action switch
        {
            GateAction.Close => "closed",
            GateAction.Reopen => "open",
            _ => state
        };
        var finalRelease = release is not null && plan.Approval?.Links is { } finalLinks ? release with { Links = finalLinks } : release;
        var after = before.Count == 0 && !bypass
            ? PlanRelease(finalRelease, afterState, baseRef, plan.Approval, number) : [];
        var claimRecord = before.Count + after.Count > 0 ? null : release?.Record;
        var claimDecision = ProjectReleasedIssue(plan.Approval, release, before.Count > 0 ? before : after);
        var claim = afterState == "open" && baseRef == "main"
            ? await CollectClaimAsync(pull, claimDecision, claimRecord, number, setOperation) : null;

        if (claim is not null && (before.Count > 0 || after.Count > 0))
        {
            claim = claim with { PullHasLabel = false };
        }

        MilestonePlan? milestone = null;

        if (afterState == "open" && baseRef == "main")
        {
            var milestoneRelease = claimRecord is null ? null : release;
            milestone = await CollectMilestoneAsync(claim, milestoneRelease, number, setOperation);
        }

        await ApplyReleaseAsync(before, release, number, setOperation);
        await ApplyGateAsync(plan, number, setOperation);
        await ApplyReleaseAsync(after, release, number, setOperation);
        await ApplyClaimAsync(claim, number, user.Login!, setOperation);
        await ApplyMilestoneAsync(milestone, number, setOperation);
    }

    private async Task<GatePlan> PlanBypassAsync(PullRequest pull, ReleaseSnapshot? release, int number, Action<string> setOperation)
    {
        if (pull.Base?.Ref != "main" || pull.State != ItemState.Open) return new GatePlan(GateAction.None);

        setOperation("read linked issues");
        var links = release?.Links ?? await closingIssues.ReadAsync(number, CancellationToken.None);
        var (approved, denial, issue, comments) = await CheckLinkedIssuesAsync(links, number, pull.User!.Login!);

        return new GatePlan(GateAction.None, Approval: new ApprovalDecision(approved, denial, links, issue, comments));
    }

    private async Task<GatePlan> PlanGateAsync(PullRequest pull, PullEvent pullEvent, int number, Action<string> setOperation)
    {
        var author = pull.User?.Login ?? throw new InvalidOperationException("Invalid pull request response.");
        var baseRef = pull.Base?.Ref ?? throw new InvalidOperationException("Invalid pull request response.");
        var closed = pull.State == ItemState.Closed;

        if (closed && !await CanReopenAsync(pullEvent, baseRef, number, setOperation))
        {
            return new GatePlan(GateAction.None);
        }

        ApprovalDecision? decision = null;
        var exempt = false;

        if (baseRef == "main")
        {
            setOperation("read changed files");

            using (originHandler.TrackPages())
            {
                var files = await github.PullRequest.Files(settings.Owner, settings.Repository, number, new ApiOptions { PageSize = 100 });
                exempt = files.Count > 0 && files.Count == pull.ChangedFiles && files.All(IsExemptChange);
            }

            setOperation("read linked issues");
            decision = await FindApprovalAsync(number, author, pullEvent, exempt);
        }

        if (decision?.Approved is not null || exempt)
        {
            if (!closed)
            {
                return new GatePlan(GateAction.None, Approval: decision);
            }

            var reason = decision?.Approved is { } approved
                ? $"references approved issue {approved.Repository}#{approved.Number}"
                : "only changes files in docs/ or lang/";

            return new GatePlan(GateAction.Reopen, $"Thanks, @{author}! This pull request {reason}, so it has been reopened.", decision);
        }

        if (closed)
        {
            return new GatePlan(GateAction.None, Approval: decision);
        }

        setOperation("read gate history");
        var (comments, events) = await ReadHistoryAsync(number);
        var body = CloseComment(pull, decision?.Denial);
        var latest = events.Where(item => item.Event == EventInfoState.Closed || item.Event == EventInfoState.Reopened)
            .Select(item => (DateTimeOffset?)item.CreatedAt).Max();
        var reusable = comments.Any(comment => IsReusable(comment, body, latest));

        return new GatePlan(GateAction.Close, reusable ? null : body, decision);
    }

    private async Task<bool> CanReopenAsync(PullEvent pullEvent, string baseRef, int number, Action<string> setOperation)
    {
        if (pullEvent.Action != "edited" || pullEvent.Changes?.Body is null || baseRef != "main")
        {
            return false;
        }

        setOperation("read gate history");
        var (comments, events) = await ReadHistoryAsync(number);

        return ClosedByGate(comments, events);
    }

    private async Task ApplyGateAsync(GatePlan plan, int number, Action<string> setOperation)
    {
        if (plan.Action == GateAction.Reopen)
        {
            setOperation("reopen pull request");
            await github.PullRequest.Update(settings.Owner, settings.Repository, number, new PullRequestUpdate { State = ItemState.Open });
        }

        if (plan.Comment is not null)
        {
            setOperation("comment on pull request");
            await github.Issue.Comment.Create(settings.Owner, settings.Repository, number, plan.Comment);
        }

        if (plan.Action == GateAction.Close)
        {
            setOperation("close pull request");
            await github.PullRequest.Update(settings.Owner, settings.Repository, number, new PullRequestUpdate { State = ItemState.Closed });
        }
    }
    private static bool IsExempt(string? path)
        => path is not null &&
           (path.StartsWith("docs/", StringComparison.Ordinal) || path.StartsWith("lang/", StringComparison.Ordinal));

    private static bool IsExemptChange(PullRequestFile file)
        => IsExempt(file.FileName) &&
           (string.IsNullOrEmpty(file.PreviousFileName) || IsExempt(file.PreviousFileName));

    private static bool IsReusable(Comment comment, string body, DateTimeOffset? latest)
        => comment.User?.Login == "github-actions[bot]" && comment.Body == body &&
           comment.CreatedAt != default && (latest is null || comment.CreatedAt > latest);

    private string CloseComment(PullRequest pull, string? denial)
    {
        var link = $"[README.md#contributing](https://github.com/{settings.Owner}/{settings.Repository}/blob/main/README.md#contributing)";
        var prefix = $"Thanks for the PR, @{pull.User!.Login}! ";
        string reason;

        if (pull.Base!.Ref != "main")
        {
            reason = $"Pull requests go into `main`, not `{pull.Base.Ref}`, so this one is closed. Please open a new pull request against `main`.";
        }
        else if (denial is not null)
        {
            reason = $"Issue {denial} so this pull request is closed. Edit the description to link an approved issue using `Fixes #NNN` or `Closes #NNN`, then save it to reopen automatically.";
        }
        else
        {
            reason =
                "LaraSharp takes pull requests only for issues a maintainer has approved, so this one is closed. Edit the description to link an approved issue using `Fixes #NNN` or `Closes #NNN`, then save it to reopen automatically.";
        }

        return $"{prefix}{reason} See {link}.\n\n{Marker}";
    }

    private enum GateAction
    {
        None,
        Close,
        Reopen
    }

    private sealed record ApprovalDecision(
        ClosingIssue? Approved,
        string? Denial,
        IReadOnlyList<ClosingIssue>? Links = null,
        IssueSnapshot? Issue = null,
        List<Comment>? Comments = null);

    private sealed record GatePlan(GateAction Action, string? Comment = null, ApprovalDecision? Approval = null);
}
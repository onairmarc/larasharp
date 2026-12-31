using LaraSharp.Tools.GitHub;
using Microsoft.Extensions.Logging;
using Octokit;

namespace LaraSharp.Tools.ReleaseSync;

internal sealed partial class ReleaseSync(ToolSettings settings, GitHubClient github, GitHubOriginHandler originHandler, ILogger<ReleaseSync> logger)
{
    public async Task<bool> RunAsync(int releaseNumber, int milestoneNumber)
    {
        var operation = "read milestone";
        var resource = milestoneNumber;

        try
        {
            var milestone = await github.Issue.Milestone.Get(settings.Owner, settings.Repository, milestoneNumber);

            if (milestone is null || milestone.State != ItemState.Open)
            {
                throw new InvalidOperationException("Milestone is not open.");
            }

            operation = "read release pull request";
            resource = releaseNumber;
            var release = await github.PullRequest.Get(settings.Owner, settings.Repository, releaseNumber);

            if (release is null || release.State != ItemState.Open || release.Number != releaseNumber ||
                string.IsNullOrWhiteSpace(release.Base?.Sha) || string.IsNullOrWhiteSpace(release.Base.Ref))
            {
                throw new InvalidOperationException("Invalid release pull request.");
            }

            operation = "parse release notes";
            var (baseRef, hashes) = ParseNotes(release.Body ?? "");
            operation = "compare release commits";
            var commits = await ReadComparisonAsync(baseRef, release.Base.Sha);
            operation = "read commit pull requests";
            var (candidates, unmatched) = await ReadCandidatesAsync(hashes, commits, release.Base.Ref);
            operation = "read pull request files";
            var selected = await SelectAsync(release, candidates, number => resource = number);

            foreach (var pull in selected)
            {
                if (pull.Milestone == milestoneNumber)
                {
                    continue;
                }

                resource = pull.Number;
                operation = "set pull request milestone";
                await github.Issue.Update(settings.Owner, settings.Repository, pull.Number, new IssueUpdate { Milestone = milestoneNumber });
            }

            if (unmatched.Count > 0)
            {
                logger.LogError("[LaraSharp.Tools] No merged pull request found for release commits {Commits}.", string.Join(", ", unmatched));

                return false;
            }

            return true;
        }
        catch (Exception exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to {Operation} for resource {Resource}. Failure type: {FailureType}; HTTP status: {HttpStatus}.",
                operation, resource, exception.GetType().Name, FailureDetails.HttpStatus(exception));

            return false;
        }
    }

    private async Task<(SortedDictionary<int, CommitPullRequest>, List<string>)> ReadCandidatesAsync(
        List<string> hashes, HashSet<string> commits, string baseRef)
    {
        var candidates = new SortedDictionary<int, CommitPullRequest>();
        var unmatched = new List<string>();

        foreach (var hash in hashes)
        {
            if (!commits.Contains(hash))
            {
                throw new InvalidOperationException("Release commit is outside the comparison.");
            }

            using var scope = originHandler.TrackPages();
            var pulls = await github.Repository.Commit.PullRequests(settings.Owner, settings.Repository, hash, new ApiOptions { PageSize = 100 });
            var matching = pulls.Where(pull => IsMatchingPull(pull, baseRef, commits)).ToList();

            if (matching.Count == 0)
            {
                unmatched.Add(hash);
            }

            foreach (var pull in matching)
            {
                candidates[pull.Number] = pull;
            }
        }

        return (candidates, unmatched);
    }

    private static bool IsMatchingPull(CommitPullRequest pull, string baseRef, HashSet<string> commits)
    {
        if (pull.Number <= 0 || pull.MergedAt is null || pull.Base?.Ref != baseRef)
        {
            return false;
        }

        return pull.MergeCommitSha is not null && commits.Contains(pull.MergeCommitSha);
    }

    private async Task<List<(int Number, int? Milestone)>> SelectAsync(
        PullRequest release, SortedDictionary<int, CommitPullRequest> candidates, Action<int> setResource)
    {
        var selected = new List<(int Number, int? Milestone)> { (release.Number, release.Milestone?.Number) };

        foreach (var (number, pull) in candidates)
        {
            setResource(number);
            using var scope = originHandler.TrackPages();
            var files = await github.PullRequest.Files(settings.Owner, settings.Repository, number, new ApiOptions { PageSize = 100 });

            if (number != release.Number && files.Any(file => IsRuntime(file.FileName) || IsRuntime(file.PreviousFileName)))
            {
                selected.Add((pull.Number, pull.Milestone?.Number));
            }
        }

        return selected;
    }

    private static bool IsRuntime(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("/docs/", StringComparison.OrdinalIgnoreCase) || path.EndsWith("Tests.cs", StringComparison.Ordinal) ||
            path.Contains("/tests/", StringComparison.OrdinalIgnoreCase) || path.Contains(".Tests/", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return path.StartsWith("src/LaraSharp/", StringComparison.Ordinal) || path.StartsWith("src/LaraSharp.Generators/", StringComparison.Ordinal) ||
               path.StartsWith("src/LaraSharp.Analyzers/", StringComparison.Ordinal);
    }

}
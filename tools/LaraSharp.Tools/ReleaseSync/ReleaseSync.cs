using Microsoft.Extensions.Logging;
using Octokit;

namespace LaraSharp.Tools;

internal sealed partial class ReleaseSync(ToolSettings settings, GitHubClient github, ILogger<ReleaseSync> logger)
{
    private const string Accept = "application/vnd.github+json";
    private string RepositoryPath => $"repos/{Uri.EscapeDataString(settings.Owner)}/{Uri.EscapeDataString(settings.Repository)}";

    public async Task<bool> RunAsync(int releaseNumber, int milestoneNumber)
    {
        var operation = "read milestone";
        var resource = milestoneNumber;
        try
        {
            var milestone = await GetAsync<MilestoneData>($"{RepositoryPath}/milestones/{milestoneNumber}");
            if (milestone?.State != "open")
            {
                throw new InvalidOperationException("Milestone is not open.");
            }
            operation = "read release pull request";
            resource = releaseNumber;
            var release = await GetAsync<PullData>($"{RepositoryPath}/pulls/{releaseNumber}");
            if (release?.State != "open" || release.Number != releaseNumber ||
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
                if (pull.Milestone?.Number == milestoneNumber)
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
        catch (Exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to {Operation} for resource {Resource}.", operation, resource);
            return false;
        }
    }

    private async Task<(SortedDictionary<int, PullData>, List<string>)> ReadCandidatesAsync(
        List<string> hashes, HashSet<string> commits, string baseRef)
    {
        var candidates = new SortedDictionary<int, PullData>();
        var unmatched = new List<string>();
        foreach (var hash in hashes)
        {
            if (!commits.Contains(hash))
            {
                throw new InvalidOperationException("Release commit is outside the comparison.");
            }
            var pulls = await ReadPagesAsync<PullData>($"{RepositoryPath}/commits/{hash}/pulls?per_page=100");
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

    private static bool IsMatchingPull(PullData pull, string baseRef, HashSet<string> commits)
    {
        if (pull.Number <= 0 || pull.MergedAt is null || pull.Base?.Ref != baseRef)
        {
            return false;
        }
        return pull.MergeCommitSha is not null && commits.Contains(pull.MergeCommitSha);
    }

    private async Task<List<PullData>> SelectAsync(PullData release, SortedDictionary<int, PullData> candidates, Action<int> setResource)
    {
        var selected = new List<PullData> { release };
        foreach (var (number, pull) in candidates)
        {
            setResource(number);
            var files = await ReadPagesAsync<FileData>($"{RepositoryPath}/pulls/{number}/files?per_page=100");
            if (number != release.Number && files.Any(file => IsRuntime(file.Filename) || IsRuntime(file.PreviousFilename)))
            {
                selected.Add(pull);
            }
        }
        return selected;
    }

    private static bool IsRuntime(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.EndsWith("Tests.cs", StringComparison.Ordinal) ||
            path.Contains("/tests/", StringComparison.OrdinalIgnoreCase) || path.Contains(".Tests/", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        return path.StartsWith("Laravel/", StringComparison.Ordinal) || path.StartsWith("Laravel.Generators/", StringComparison.Ordinal);
    }

    private sealed class MilestoneData { public int Number { get; set; } public string? State { get; set; } }
    private sealed class BranchData { public string? Ref { get; set; } public string? Sha { get; set; } }
    private sealed class PullData
    {
        public int Number { get; set; }
        public string? State { get; set; }
        public string? Body { get; set; }
        public BranchData? Base { get; set; }
        public DateTimeOffset? MergedAt { get; set; }
        public string? MergeCommitSha { get; set; }
        public MilestoneData? Milestone { get; set; }
    }
    private sealed class FileData { public string? Filename { get; set; } public string? PreviousFilename { get; set; } }
    private sealed class CommitData { public string? Sha { get; set; } }
    private sealed class ComparisonData { public string? Status { get; set; } public CommitData[]? Commits { get; set; } }
}

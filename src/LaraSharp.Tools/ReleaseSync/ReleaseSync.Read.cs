using System.Text.RegularExpressions;

namespace LaraSharp.Tools.ReleaseSync;

internal sealed partial class ReleaseSync
{
    private (string Base, List<string> Hashes) ParseNotes(string body)
    {
        var prefix = Regex.Escape($"https://github.com/{settings.Owner}/{settings.Repository}/");
        var comparison = Regex.Match(body, prefix + @"compare/([^\s)]+?)\.\.\.([^/\s)]+)", RegexOptions.CultureInvariant);

        if (!comparison.Success)
        {
            throw new InvalidOperationException("Missing repository comparison.");
        }

        var matches = Regex.Matches(body, @"\(\[[0-9a-fA-F]+\]\(" + prefix + @"commit/([0-9a-fA-F]{40})\)\)", RegexOptions.CultureInvariant);
        var hashes = matches.Select(match => match.Groups[1].Value.ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList();

        if (hashes.Count == 0)
        {
            throw new InvalidOperationException("Missing release commits.");
        }

        return (comparison.Groups[1].Value, hashes);
    }

    private async Task<HashSet<string>> ReadComparisonAsync(string baseRef, string head)
    {
        using var scope = originHandler.TrackPages();
        var comparison = await github.Repository.Commit.Compare(settings.Owner, settings.Repository, baseRef, head, new Octokit.ApiOptions { PageSize = 100 });

        if (comparison?.Status is not ("ahead" or "identical") || comparison.Commits is null)
        {
            throw new InvalidOperationException("Invalid comparison.");
        }

        var commits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var commit in comparison.Commits)
        {
            if (string.IsNullOrWhiteSpace(commit.Sha))
            {
                throw new InvalidOperationException("Invalid commit.");
            }

            commits.Add(commit.Sha);
        }

        return commits;
    }

}
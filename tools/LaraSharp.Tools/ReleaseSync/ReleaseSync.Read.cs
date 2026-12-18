using System.Text.RegularExpressions;

namespace LaraSharp.Tools;

internal sealed partial class ReleaseSync
{
    private (string Base, List<string> Hashes) ParseNotes(string body)
    {
        var prefix = Regex.Escape($"https://github.com/{settings.Owner}/{settings.Repository}/");
        var comparison = Regex.Match(body, prefix + @"compare/([^/\s)]+?)\.\.\.([^/\s)]+)", RegexOptions.CultureInvariant);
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

    private async Task<T?> GetAsync<T>(string path)
        => (await github.Connection.Get<T>(new Uri(path, UriKind.Relative), new Dictionary<string, string>(), Accept, CancellationToken.None)).Body;

    private async Task<HashSet<string>> ReadComparisonAsync(string baseRef, string head)
    {
        var path = $"{RepositoryPath}/compare/{Uri.EscapeDataString(baseRef)}...{Uri.EscapeDataString(head)}?per_page=100";
        Uri? next = new(settings.ApiBaseUri, path);
        var visited = new HashSet<Uri>();
        var commits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (next is not null)
        {
            ValidatePage(next, visited);
            var response = await github.Connection.Get<ComparisonData>(next, new Dictionary<string, string>(), Accept, CancellationToken.None);
            var comparison = response.Body;
            if (comparison?.Status is not ("ahead" or "identical") || comparison.Commits is null)
            {
                throw new InvalidOperationException("Invalid comparison.");
            }
            foreach (var commit in comparison.Commits)
            {
                if (string.IsNullOrWhiteSpace(commit.Sha))
                {
                    throw new InvalidOperationException("Invalid commit.");
                }
                commits.Add(commit.Sha);
            }
            next = NextPage(next, response.HttpResponse.Headers);
        }
        return commits;
    }

    private async Task<List<T>> ReadPagesAsync<T>(string path)
    {
        Uri? next = new(settings.ApiBaseUri, path);
        var visited = new HashSet<Uri>();
        var items = new List<T>();
        while (next is not null)
        {
            ValidatePage(next, visited);
            var response = await github.Connection.Get<T[]>(next, new Dictionary<string, string>(), Accept, CancellationToken.None);
            items.AddRange(response.Body ?? throw new InvalidOperationException("Invalid page."));
            next = NextPage(next, response.HttpResponse.Headers);
        }
        return items;
    }

    private void ValidatePage(Uri page, HashSet<Uri> visited)
    {
        var origin = settings.ApiBaseUri;
        if (!page.IsAbsoluteUri)
        {
            throw new InvalidOperationException("Invalid pagination target.");
        }
        var sameScheme = string.Equals(page.Scheme, origin.Scheme, StringComparison.OrdinalIgnoreCase);
        var sameHost = string.Equals(page.IdnHost, origin.IdnHost, StringComparison.OrdinalIgnoreCase);
        if (!sameScheme || !sameHost || page.Port != origin.Port || !string.IsNullOrEmpty(page.UserInfo))
        {
            throw new InvalidOperationException("Invalid pagination target.");
        }
        if (!visited.Add(page))
        {
            throw new InvalidOperationException("Invalid pagination target.");
        }
    }

    private static Uri? NextPage(Uri current, IReadOnlyDictionary<string, string> headers)
    {
        if (headers.TryGetValue("Link", out var links))
        {
            foreach (Match match in LinkPattern().Matches(links))
            {
                if (match.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("next", StringComparer.Ordinal))
                {
                    return new Uri(current, match.Groups[1].Value);
                }
            }
        }
        return null;
    }

    [GeneratedRegex("<([^>]*)>\\s*;\\s*rel\\s*=\\s*\"?([^\",;]+)\"?", RegexOptions.CultureInvariant)]
    private static partial Regex LinkPattern();
}

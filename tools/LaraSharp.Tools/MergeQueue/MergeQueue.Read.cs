using System.Text.RegularExpressions;

namespace LaraSharp.Tools;

internal sealed partial class MergeQueue
{
    private async Task<List<WorkflowRun>> ReadRunsAsync(string headSha)
    {
        var path = $"{RepositoryPath}/actions/runs?event=merge_group&head_sha={Uri.EscapeDataString(headSha)}&per_page=100";
        Uri? next = new(settings.ApiBaseUri, path);
        var visited = new HashSet<Uri>();
        var runs = new List<WorkflowRun>();
        while (next is not null)
        {
            ValidatePage(next, visited);
            var response = await github.Connection.Get<RunPage>(next, new Dictionary<string, string>(), Accept, CancellationToken.None);
            var items = response.Body?.WorkflowRuns ?? throw new InvalidOperationException("Invalid workflow runs response.");
            foreach (var run in items)
            {
                if (run.Id <= 0 || string.IsNullOrWhiteSpace(run.Status))
                {
                    throw new InvalidOperationException("Invalid workflow run.");
                }
                if (run.HeadSha == headSha && run.Event == "merge_group")
                {
                    runs.Add(run);
                }
            }
            next = NextPage(next, response.HttpResponse.Headers);
        }
        return runs;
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
            items.AddRange(response.Body ?? throw new InvalidOperationException("Invalid GitHub page."));
            next = NextPage(next, response.HttpResponse.Headers);
        }
        return items;
    }

    private void ValidatePage(Uri page, HashSet<Uri> visited)
    {
        ValidateOrigin(page);
        if (!visited.Add(page))
        {
            throw new InvalidOperationException("Invalid GitHub pagination target.");
        }
    }

    private void ValidateOrigin(Uri page)
    {
        if (!page.IsAbsoluteUri)
        {
            throw new InvalidOperationException("Invalid GitHub origin.");
        }
        var origin = settings.ApiBaseUri;
        var sameScheme = string.Equals(page.Scheme, origin.Scheme, StringComparison.OrdinalIgnoreCase);
        var sameHost = string.Equals(page.IdnHost, origin.IdnHost, StringComparison.OrdinalIgnoreCase);
        if (!sameScheme || !sameHost || page.Port != origin.Port || !string.IsNullOrEmpty(page.UserInfo))
        {
            throw new InvalidOperationException("Invalid GitHub origin.");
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

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace LaraSharp.Tools;

internal sealed record ClosingIssue(string Owner, string Repository, int Number);

internal sealed class ClosingIssueReader(ToolSettings settings) : IDisposable
{
    private const string Query = """
                                 query($owner: String!, $repository: String!, $pullRequest: Int!, $cursor: String) {
                                   repository(owner: $owner, name: $repository) {
                                     pullRequest(number: $pullRequest) {
                                       closingIssuesReferences(first: 100, after: $cursor) {
                                         nodes { number repository { name owner { login } } }
                                         pageInfo { hasNextPage endCursor }
                                       }
                                     }
                                   }
                                 }
                                 """;

    private readonly HttpClient _client = new(new HttpClientHandler { AllowAutoRedirect = false });

    public void Dispose()
        => _client.Dispose();

    public async Task<IReadOnlyList<ClosingIssue>> ReadAsync(int number, CancellationToken cancellationToken)
    {
        var issues = new List<ClosingIssue>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;

        do
        {
            var page = await ReadPageAsync(number, cursor, cancellationToken);

            foreach (var node in page.Nodes)
            {
                if (node is null || node.Number <= 0 || string.IsNullOrEmpty(node.Repository?.Name) || string.IsNullOrEmpty(node.Repository.Owner?.Login))
                {
                    throw new InvalidOperationException("Invalid closing issue response.");
                }

                issues.Add(new ClosingIssue(node.Repository.Owner.Login, node.Repository.Name, node.Number));
            }

            if (page.PageInfo.HasNextPage == false)
            {
                return issues;
            }

            cursor = page.PageInfo.EndCursor;

            if (string.IsNullOrEmpty(cursor) || !visited.Add(cursor))
            {
                throw new InvalidOperationException("GitHub GraphQL cursor did not advance.");
            }
        } while (true);
    }

    private async Task<ClosingIssues> ReadPageAsync(int number, string? cursor, CancellationToken cancellationToken)
    {
        var uri = new Uri(settings.ApiBaseUri, "graphql");
        var payload = new QueryRequest(Query, new QueryVariables(settings.Owner, settings.Repository, number, cursor));

        for (var redirects = 0;; redirects++)
        {
            ValidateOrigin(uri);
            using var request = new HttpRequestMessage(HttpMethod.Post, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
            request.Headers.UserAgent.ParseAdd("LaraSharp.Tools");
            request.Content = JsonContent.Create(payload);
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                if (redirects >= 3 || response.Headers.Location is null)
                {
                    throw new InvalidOperationException("Invalid GitHub redirect.");
                }

                uri = new Uri(uri, response.Headers.Location);

                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException("GitHub GraphQL request failed.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var result = await JsonSerializer.DeserializeAsync<QueryResponse>(stream, JsonSerializerOptions.Web, cancellationToken);
            var page = result?.Data?.Repository?.PullRequest?.ClosingIssuesReferences;

            if (result?.Errors is { Length: > 0 } || page?.Nodes is null || page.PageInfo?.HasNextPage is null)
            {
                throw new InvalidOperationException("Invalid GitHub GraphQL response.");
            }

            return page;
        }
    }

    private void ValidateOrigin(Uri uri)
    {
        var origin = settings.ApiBaseUri;

        if (!uri.IsAbsoluteUri)
        {
            throw new InvalidOperationException("GitHub request target has a different origin.");
        }

        var sameScheme = string.Equals(origin.Scheme, uri.Scheme, StringComparison.OrdinalIgnoreCase);
        var sameHost = string.Equals(origin.IdnHost, uri.IdnHost, StringComparison.OrdinalIgnoreCase);

        if (!sameScheme || !sameHost || origin.Port != uri.Port || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new InvalidOperationException("GitHub request target has a different origin.");
        }
    }

    private sealed record QueryRequest(string Query, QueryVariables Variables);

    private sealed record QueryVariables(string Owner, string Repository, int PullRequest, string? Cursor);

    private sealed record QueryResponse(ResponseData? Data, JsonElement[]? Errors);

    private sealed record ResponseData(ResponseRepository? Repository);

    private sealed record ResponseRepository(ResponsePullRequest? PullRequest);

    private sealed record ResponsePullRequest(ClosingIssues? ClosingIssuesReferences);

    private sealed record ClosingIssues(ClosingIssueNode?[] Nodes, PageInfo PageInfo);

    private sealed record ClosingIssueNode(int Number, IssueRepository? Repository);

    private sealed record IssueRepository(string? Name, IssueOwner? Owner);

    private sealed record IssueOwner(string? Login);

    private sealed record PageInfo(bool? HasNextPage, string? EndCursor);
}
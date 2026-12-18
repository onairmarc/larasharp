using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Octokit;

namespace LaraSharp.Tools;

internal sealed partial class MergeQueue(ToolSettings settings, GitHubClient github, ILogger<MergeQueue> logger) : IDisposable
{
    private const string Accept = "application/vnd.github+json";
    private const string Query = """
        query($owner: String!, $repository: String!, $pullRequest: Int!) {
          repository(owner: $owner, name: $repository) {
            pullRequest(number: $pullRequest) { mergeQueueEntry { enqueuer { login } } }
          }
        }
        """;
    private string RepositoryPath => $"repos/{Uri.EscapeDataString(settings.Owner)}/{Uri.EscapeDataString(settings.Repository)}";
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false });

    public void Dispose() => _http.Dispose();

    public async Task<bool> RunAsync()
    {
        var number = 0;
        var runId = 0L;
        var operation = "read merge group event";
        try
        {
            await using var stream = File.OpenRead(settings.EventPath);
            var payload = await JsonSerializer.DeserializeAsync<MergeEvent>(stream);
            var group = payload?.MergeGroup;
            var match = RefPattern().Match(group?.HeadRef ?? "");
            if (!match.Success || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out number) ||
                number <= 0 || string.IsNullOrWhiteSpace(group?.HeadSha))
            {
                throw new InvalidOperationException("Invalid merge group event.");
            }

            operation = "read merge queue enqueuer";
            var enqueuer = await ReadEnqueuerAsync(number);
            operation = "read repository role";
            var role = await GetAsync<Role>($"{RepositoryPath}/collaborators/{Uri.EscapeDataString(enqueuer)}/permission");
            if (string.IsNullOrWhiteSpace(role?.RoleName))
            {
                throw new InvalidOperationException("Invalid repository role.");
            }
            if (role.RoleName is "admin" or "maintain")
            {
                return true;
            }

            operation = "read workflow runs";
            var runs = await ReadRunsAsync(group.HeadSha);
            operation = "read comments";
            var comments = await ReadPagesAsync<Comment>($"{RepositoryPath}/issues/{number}/comments?per_page=100");
            var marker = $"<!-- merge-queue:rejected pr={number} head={group.HeadSha} enqueuer={enqueuer} -->";
            if (!comments.Any(comment => comment.User?.Login == "github-actions[bot]" &&
                comment.Body?.Contains(marker, StringComparison.Ordinal) == true))
            {
                operation = "create rejection comment";
                var body = $"Only a repository admin or maintainer can merge, so this was taken out of the merge queue (queued by @{enqueuer}). A maintainer will merge it.\n\n{marker}";
                await github.Issue.Comment.Create(settings.Owner, settings.Repository, number, body);
            }

            foreach (var run in runs.Where(run => run.Id != settings.RunId && run.Status != "completed"))
            {
                operation = "cancel workflow run";
                runId = run.Id;
                await github.Connection.Post(new Uri($"{RepositoryPath}/actions/runs/{run.Id}/cancel", UriKind.Relative), CancellationToken.None);
            }
            return false;
        }
        catch (Exception)
        {
            logger.LogError("[LaraSharp.Tools] Failed to {Operation} for pull request {PullRequestNumber}, workflow run {RunId}.", operation, number, runId);
            throw;
        }
    }

    private async Task<string> ReadEnqueuerAsync(int number)
    {
        var uri = new Uri(settings.ApiBaseUri, "graphql");
        var payload = new { query = Query, variables = new { owner = settings.Owner, repository = settings.Repository, pullRequest = number } };
        for (var redirects = 0; ; redirects++)
        {
            ValidateOrigin(uri);
            using var request = new HttpRequestMessage(HttpMethod.Post, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
            request.Headers.UserAgent.ParseAdd("LaraSharp.Tools");
            request.Content = JsonContent.Create(payload);
            using var response = await _http.SendAsync(request);
            if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                if (redirects >= 3 || response.Headers.Location is null)
                {
                    throw new InvalidOperationException("Invalid GitHub redirect.");
                }
                uri = new Uri(uri, response.Headers.Location);
                continue;
            }
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync();
            var result = await JsonSerializer.DeserializeAsync<GraphResponse>(stream, JsonSerializerOptions.Web);
            var login = result?.Data?.Repository?.PullRequest?.MergeQueueEntry?.Enqueuer?.Login;
            if (result?.Errors is { Length: > 0 } || string.IsNullOrWhiteSpace(login))
            {
                throw new InvalidOperationException("Invalid merge queue response.");
            }
            return login;
        }
    }

    private async Task<T?> GetAsync<T>(string path)
        => (await github.Connection.Get<T>(new Uri(path, UriKind.Relative), new Dictionary<string, string>(), Accept, CancellationToken.None)).Body;

    [GeneratedRegex(@"/pr-([0-9]+)-[0-9a-f]+$", RegexOptions.CultureInvariant)]
    private static partial Regex RefPattern();

    private sealed class MergeEvent
    {
        [JsonPropertyName("merge_group")] public Group? MergeGroup { get; set; }
    }
    private sealed class Group
    {
        [JsonPropertyName("head_ref")] public string? HeadRef { get; set; }
        [JsonPropertyName("head_sha")] public string? HeadSha { get; set; }
    }
    private sealed class GraphResponse
    {
        public GraphData? Data { get; set; }
        public object[]? Errors { get; set; }
    }
    private sealed class GraphData { public GraphRepository? Repository { get; set; } }
    private sealed class GraphRepository { public GraphPull? PullRequest { get; set; } }
    private sealed class GraphPull { public GraphEntry? MergeQueueEntry { get; set; } }
    private sealed class GraphEntry { public GraphUser? Enqueuer { get; set; } }
    private sealed class GraphUser { public string? Login { get; set; } }
    private sealed class Role { public string? RoleName { get; set; } }
    private sealed class Comment
    {
        public GraphUser? User { get; set; }
        public string? Body { get; set; }
    }
    private sealed class WorkflowRun
    {
        public long Id { get; set; }
        public string? Status { get; set; }
        public string? HeadSha { get; set; }
        public string? Event { get; set; }
    }
    private sealed class RunPage { public WorkflowRun[]? WorkflowRuns { get; set; } }
}

using LaraSharp.Tools.GitHub;
using Octokit.GraphQL;
using Octokit.GraphQL.Model;
using Octokit.Internal;
using static Octokit.GraphQL.Variable;
using InMemoryCredentialStore = Octokit.GraphQL.Internal.InMemoryCredentialStore;

namespace LaraSharp.Tools.PullRequestGate;

internal sealed record ClosingIssue(string Owner, string Repository, int Number);

internal sealed class ClosingIssueReader : IDisposable
{
    private readonly GitHubOriginHandler _guard;
    private readonly HttpClient _http;
    private readonly ToolSettings _settings;

    public ClosingIssueReader(ToolSettings settings)
    {
        _settings = settings;
        _guard = new GitHubOriginHandler(settings.ApiBaseUri);
        _http = new HttpClient(new OctokitRedirectHandler(_guard));
    }

    public void Dispose()
        => _http.Dispose();

    private Connection Connect()
    {
        var endpoint = _settings.ApiBaseUri.AbsolutePath.EndsWith("/api/v3/", StringComparison.OrdinalIgnoreCase)
            ? new Uri(_settings.ApiBaseUri, "../graphql")
            : new Uri(_settings.ApiBaseUri, "graphql");

        return new Connection(new ProductHeaderValue("LaraSharp.Tools"), endpoint,
            new InMemoryCredentialStore(_settings.Token), _http);
    }

    public async Task<CommentAuthorAssociation> ReadIssueAuthorAssociationAsync(int number)
    {
        var query = new Query().Repository(Var("repository"), Var("owner")).Issue(Var("number"))
            .Select(issue => (CommentAuthorAssociation?)issue.AuthorAssociation).Compile();
        var association = await Connect().Run(query, Variables(number));

        return association ?? throw new InvalidOperationException("Missing issue author association.");
    }

    public async Task<CommentAuthorAssociation> ReadPullAuthorAssociationAsync(int number)
    {
        var query = new Query().Repository(Var("repository"), Var("owner")).PullRequest(Var("number"))
            .Select(pull => (CommentAuthorAssociation?)pull.AuthorAssociation).Compile();
        var association = await Connect().Run(query, Variables(number));

        return association ?? throw new InvalidOperationException("Missing pull request author association.");
    }

    private Dictionary<string, object> Variables(int number)
        => new()
        {
            ["owner"] = _settings.Owner,
            ["repository"] = _settings.Repository,
            ["number"] = number
        };

    public async Task<IReadOnlyList<ClosingIssue>> ReadAsync(int number, CancellationToken cancellationToken)
    {
        var query = new Query()
            .Repository(Var("repository"), Var("owner"))
            .PullRequest(Var("pullRequest"))
            .ClosingIssuesReferences()
            .AllPages()
            .Select(issue => new ClosingIssue(issue.Repository.Owner.Login, issue.Repository.Name, issue.Number))
            .Compile();
        var variables = new Dictionary<string, object>
        {
            ["owner"] = _settings.Owner,
            ["repository"] = _settings.Repository,
            ["pullRequest"] = number
        };
        using var scope = _guard.TrackGraphRequests();
        var issues = (await Connect().Run(query, variables, cancellationToken)).ToList();

        return issues.Any(issue => issue.Number <= 0 || string.IsNullOrEmpty(issue.Owner) || string.IsNullOrEmpty(issue.Repository))
            ? throw new InvalidOperationException("Invalid closing issue response.")
            : issues;

    }

    private sealed class OctokitRedirectHandler(GitHubOriginHandler guard) : HttpMessageHandler
    {
        private readonly HttpClientAdapter _adapter = new(() => guard);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var clone = await HttpClientAdapter.CloneHttpRequestMessageAsync(request);

            return await _adapter.SendAsync(clone, cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _adapter.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
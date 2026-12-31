using System.Net;
using System.Text.Json;
using Json.Schema;
using Octokit.Internal;

namespace LaraSharp.Tools.GitHub;

internal sealed class GitHubOriginHandler(Uri origin) : DelegatingHandler(HttpMessageHandlerFactory.CreateDefault())
{
    private static readonly JsonSchema FirstGraphPage = BuildGraphPageSchema("data", "repository", "pullRequest", "closingIssuesReferences");
    private static readonly JsonSchema NextGraphPage = BuildGraphPageSchema("data", "node", "closingIssuesReferences");
    private readonly AsyncLocal<HashSet<Uri>?> _visitedPages = new();
    private readonly AsyncLocal<HashSet<string>?> _visitedGraphRequests = new();

    public IDisposable TrackPages()
    {
        var previous = _visitedPages.Value;
        _visitedPages.Value = [];

        return new PageScope(_visitedPages, previous);
    }

    public IDisposable TrackGraphRequests()
    {
        var previous = _visitedGraphRequests.Value;
        _visitedGraphRequests.Value = [];

        return new CursorScope(_visitedGraphRequests, previous);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri ?? throw new InvalidOperationException("Missing GitHub request target.");
        ValidateOrigin(uri);

        if (request.Method == HttpMethod.Get && _visitedPages.Value is { } visited && !visited.Add(uri))
        {
            throw new InvalidOperationException("GitHub pagination target repeated.");
        }

        var graphSubquery = false;

        if (request.Method == HttpMethod.Post && _visitedGraphRequests.Value is { } requests && request.Content is not null)
        {
            var redirected = request.Options.TryGetValue(new HttpRequestOptionsKey<int>(HttpClientAdapter.RedirectCountKey), out var redirectCount) &&
                             redirectCount > 0;

            if (!redirected && !requests.Add(await request.Content.ReadAsStringAsync(cancellationToken)))
            {
                throw new InvalidOperationException("GitHub GraphQL request repeated.");
            }

            graphSubquery = requests.Count > 1;
        }

        var response = await base.SendAsync(request, cancellationToken);

        if (request.Method == HttpMethod.Post && _visitedGraphRequests.Value is not null && response.IsSuccessStatusCode)
        {
            try
            {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

                if (!(graphSubquery ? NextGraphPage : FirstGraphPage).Evaluate(document.RootElement).IsValid)
                {
                    throw new InvalidOperationException("Invalid GitHub GraphQL page.");
                }
            }
            catch
            {
                response.Dispose();

                throw;
            }
        }

        if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther or
            HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
        {
            try
            {
                if (response.Headers.Location is not { } location ||
                    request.Options.TryGetValue(new HttpRequestOptionsKey<int>(HttpClientAdapter.RedirectCountKey), out var count) && count >= 3)
                {
                    throw new InvalidOperationException("Invalid GitHub redirect.");
                }

                var target = new Uri(uri, location);
                ValidateOrigin(target);
                response.Headers.Location = target;
            }
            catch
            {
                response.Dispose();

                throw;
            }
        }
        else if ((int)response.StatusCode is >= 300 and < 400)
        {
            response.Dispose();

            throw new InvalidOperationException("Unsupported GitHub redirect response.");
        }

        return response;
    }

    private void ValidateOrigin(Uri uri)
    {
        if (!uri.IsAbsoluteUri || !string.Equals(origin.Scheme, uri.Scheme, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(origin.IdnHost, uri.IdnHost, StringComparison.OrdinalIgnoreCase) ||
            origin.Port != uri.Port || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new InvalidOperationException("GitHub request target has a different origin.");
        }
    }

    private static JsonSchema BuildGraphPageSchema(params string[] path)
    {
        var pageInfo = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(("hasNextPage", new JsonSchemaBuilder().Type(SchemaValueType.Boolean)))
            .Required("hasNextPage", "endCursor");
        var schema = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(("nodes", new JsonSchemaBuilder().Type(SchemaValueType.Array)), ("pageInfo", pageInfo))
            .Required("nodes", "pageInfo");

        foreach (var name in path.Reverse())
        {
            schema = new JsonSchemaBuilder().Type(SchemaValueType.Object).Properties((name, schema)).Required(name);
        }

        return schema.Build();
    }

    private sealed class PageScope(AsyncLocal<HashSet<Uri>?> current, HashSet<Uri>? previous) : IDisposable
    {
        public void Dispose()
            => current.Value = previous;
    }

    private sealed class CursorScope(AsyncLocal<HashSet<string>?> current, HashSet<string>? previous) : IDisposable
    {
        public void Dispose()
            => current.Value = previous;
    }
}
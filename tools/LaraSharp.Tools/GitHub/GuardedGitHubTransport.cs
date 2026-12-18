using System.Net;
using System.Text;
using Octokit;
using Octokit.Internal;

namespace LaraSharp.Tools;

internal sealed class GuardedGitHubTransport(Uri origin) : IHttpClient
{
    private readonly HttpClient _client = new(new HttpClientHandler { AllowAutoRedirect = false });

    public async Task<IResponse> Send(IRequest request, CancellationToken cancellationToken, Func<object, object>? preprocessResponseBody = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        if (request.Timeout != TimeSpan.Zero)
        {
            timeout.CancelAfter(request.Timeout);
        }

        var uri = new Uri(request.BaseAddress, request.Endpoint);
        var method = request.Method;
        var body = request.Body as string;

        if (request.Body is not null && body is null)
        {
            throw new InvalidOperationException("Unsupported request body.");
        }

        for (var redirects = 0;; redirects++)
        {
            ValidateOrigin(uri);
            using var message = CreateMessage(request, uri, method, body);
            using var response = await _client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

            if (IsRedirect(response.StatusCode))
            {
                uri = RedirectTarget(uri, response, redirects);

                if (response.StatusCode == HttpStatusCode.SeeOther)
                {
                    method = HttpMethod.Get;
                    body = null;
                }

                continue;
            }

            if ((int)response.StatusCode is >= 300 and < 400)
            {
                throw new InvalidOperationException("Unsupported GitHub redirect response.");
            }

            var content = await response.Content.ReadAsStringAsync(timeout.Token);
            var result = preprocessResponseBody is null ? content : preprocessResponseBody(content);
            var headers = response.Headers.ToDictionary(h => h.Key, h => string.Join(", ", h.Value), StringComparer.OrdinalIgnoreCase);

            return new GitHubResponse(response.StatusCode, result, headers, response.Content.Headers.ContentType?.MediaType ?? "");
        }
    }

    public void SetRequestTimeout(TimeSpan timeout)
        => _client.Timeout = timeout;

    public void Dispose()
        => _client.Dispose();

    private static HttpRequestMessage CreateMessage(IRequest request, Uri uri, HttpMethod method, string? body)
    {
        var message = new HttpRequestMessage(method, uri);

        try
        {
            foreach (var header in request.Headers)
            {
                message.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            if (body is not null)
            {
                message.Content = new StringContent(body, Encoding.UTF8, request.ContentType);
            }

            return message;
        }
        catch
        {
            message.Dispose();

            throw;
        }
    }

    private Uri RedirectTarget(Uri uri, HttpResponseMessage response, int redirects)
    {
        if (redirects == 3 || response.Headers.Location is null)
        {
            throw new InvalidOperationException("GitHub redirect limit reached or location missing.");
        }

        var target = new Uri(uri, response.Headers.Location);
        ValidateOrigin(target);

        return target;
    }

    private void ValidateOrigin(Uri uri)
    {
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

    private static bool IsRedirect(HttpStatusCode status)
        => status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther or
            HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private sealed class GitHubResponse(HttpStatusCode status, object body, Dictionary<string, string> headers, string contentType) : IResponse
    {
        public object Body { get; } = body;
        public IReadOnlyDictionary<string, string> Headers { get; } = headers;
        public ApiInfo ApiInfo { get; } = new(new Dictionary<string, Uri>(), new List<string>(), new List<string>(), null, new RateLimit(headers));
        public HttpStatusCode StatusCode { get; } = status;
        public string ContentType { get; } = contentType;
    }
}
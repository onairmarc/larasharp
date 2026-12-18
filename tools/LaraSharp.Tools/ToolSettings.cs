namespace LaraSharp.Tools;

internal sealed record ToolSettings(string Owner, string Repository, string Token, string EventPath, Uri ApiBaseUri, long RunId)
{
    public static ToolSettings FromEnvironment(bool requiresEvent = true)
    {
        var repository = Environment.GetEnvironmentVariable("GITHUB_REPOSITORY");
        var token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
        var eventPath = Environment.GetEnvironmentVariable("GITHUB_EVENT_PATH");
        var apiUrl = Environment.GetEnvironmentVariable("GITHUB_API_URL") ?? "https://api.github.com";
        var parts = repository?.Split('/');

        if (parts is not { Length: 2 } || parts.Any(string.IsNullOrWhiteSpace) ||
            string.IsNullOrWhiteSpace(token) || (requiresEvent && string.IsNullOrWhiteSpace(eventPath)))
        {
            throw new ArgumentException("Missing or invalid GitHub settings.");
        }

        if (!Uri.TryCreate(apiUrl, UriKind.Absolute, out var uri))
        {
            throw new ArgumentException("Invalid GitHub API address.");
        }

        var validScheme = uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
        var hasExtraParts = !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment);

        if (!validScheme || hasExtraParts)
        {
            throw new ArgumentException("Invalid GitHub API address.");
        }

        var builder = new UriBuilder(uri) { Path = uri.AbsolutePath.TrimEnd('/') + "/" };

        _ = long.TryParse(Environment.GetEnvironmentVariable("GITHUB_RUN_ID"), out var runId);

        return new ToolSettings(parts[0], parts[1], token, eventPath ?? "", builder.Uri, runId);
    }
}

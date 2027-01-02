namespace LaraSharp.Auth;

public sealed record ApiTokenOptions
{
    public TimeSpan? Expiration { get; set; }
    /// <summary>Minimum interval between usage timestamp writes per token. Zero records every use.</summary>
    public TimeSpan UsageUpdateInterval { get; set; }
    public string TokenPrefix { get; set; } = "";
    public string[] StatefulDomains { get; set; } = [];
    public string? CsrfCookieDomain { get; set; }
    public bool RegisterMigrations { get; set; } = true;

    internal static ApiTokenSettings Create(Action<ApiTokenOptions>? configure)
    {
        var options = new ApiTokenOptions();
        configure?.Invoke(options);

        if (options.Expiration is { } lifetime && lifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(configure), "Use a positive token lifetime.");
        }

        if (options.UsageUpdateInterval < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(configure), "UsageUpdateInterval cannot be negative.");
        }

        if (options.TokenPrefix is null || options.TokenPrefix.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')))
        {
            throw new ArgumentException("Use letters, digits, underscores, periods, or hyphens in the token prefix.", nameof(configure));
        }

        ArgumentNullException.ThrowIfNull(options.StatefulDomains);

        if (!options.StatefulDomains.All(IsValidStatefulDomain))
        {
            throw new ArgumentException("Stateful domains must be host names with an optional port.", nameof(configure));
        }

        if (options.CsrfCookieDomain is { } cookieDomain && Uri.CheckHostName(cookieDomain.TrimStart('.')) != UriHostNameType.Dns)
        {
            throw new ArgumentException("Use a DNS name for the CSRF cookie domain.", nameof(configure));
        }

        return new ApiTokenSettings(options);
    }

    private static bool IsValidStatefulDomain(string domain)
        => !string.IsNullOrWhiteSpace(domain)
           && Uri.TryCreate($"https://{domain}", UriKind.Absolute, out var uri)
           && (uri.Authority.Equals(domain, StringComparison.OrdinalIgnoreCase)
               || $"{uri.Host}:{uri.Port}".Equals(domain, StringComparison.OrdinalIgnoreCase));
}

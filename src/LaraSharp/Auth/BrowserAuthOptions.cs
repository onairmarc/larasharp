using Microsoft.AspNetCore.Http.HttpResults;

namespace LaraSharp.Auth;

public sealed record BrowserAuthOptions
{
    private static readonly TimeSpan MaxRememberLifetime = TimeSpan.FromDays(400);

    public bool RegisterMigrations { get; set; } = true;
    public string? LoginPath { get; set; }
    public string AuthenticatedPath { get; set; } = "/";
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromHours(2);
    public TimeSpan RememberLifetime { get; set; } = MaxRememberLifetime;

    internal static BrowserAuthOptions Create(Action<BrowserAuthOptions>? configure)
    {
        var options = new BrowserAuthOptions();
        configure?.Invoke(options);

        if (!RedirectHttpResult.IsLocalUrl(options.AuthenticatedPath) ||
            options.LoginPath is { } login && (!login.StartsWith('/') || !RedirectHttpResult.IsLocalUrl(login)))
        {
            throw new ArgumentException("Authentication redirects require local paths.", nameof(configure));
        }

        if (options.SessionLifetime <= TimeSpan.Zero || options.RememberLifetime <= TimeSpan.Zero || options.RememberLifetime > MaxRememberLifetime)
        {
            throw new ArgumentOutOfRangeException(nameof(configure), "Use positive lifetimes and at most 400 days for remember me.");
        }

        // The caller can retain the mutable options after registration.
        return options with { };
    }
}

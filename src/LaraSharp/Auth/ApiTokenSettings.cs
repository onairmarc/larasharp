using System.Collections.Immutable;

namespace LaraSharp.Auth;

internal sealed class ApiTokenSettings(ApiTokenOptions options)
{
    internal TimeSpan? Expiration { get; } = options.Expiration;
    internal TimeSpan UsageUpdateInterval { get; } = options.UsageUpdateInterval;
    internal string TokenPrefix { get; } = options.TokenPrefix;
    internal ImmutableArray<string> StatefulDomains { get; } = [.. options.StatefulDomains];
    internal string? CsrfCookieDomain { get; } = options.CsrfCookieDomain;
    internal bool RegisterMigrations { get; } = options.RegisterMigrations;

    internal ApiTokenOptions CreateOptions()
        => new()
        {
            Expiration = Expiration,
            UsageUpdateInterval = UsageUpdateInterval,
            TokenPrefix = TokenPrefix,
            StatefulDomains = [.. StatefulDomains],
            CsrfCookieDomain = CsrfCookieDomain,
            RegisterMigrations = RegisterMigrations
        };

    internal bool MatchesStatefulDomain(Uri source)
        => StatefulDomains.Contains(source.Authority, StringComparer.OrdinalIgnoreCase)
           || (source.IsDefaultPort && StatefulDomains.Contains($"{source.Host}:{source.Port}", StringComparer.OrdinalIgnoreCase));
}

using System.Runtime.CompilerServices;
using LaraSharp.Auth.Database;
using LaraSharp.Auth.RBAC;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

public sealed class ApiTokens<TUser> where TUser : Authenticatable
{
    private const int DefaultPageSize = 25;
    private const int MaxPageSize = 100;
    private readonly DbContext _database;
    private readonly ApiTokenSettings _options;
    private readonly TimeProvider _clock;
    private readonly IHttpContextAccessor _accessor;

    internal ApiTokens(DbContext database, ApiTokenSettings options, TimeProvider clock, IHttpContextAccessor accessor)
    {
        _database = database;
        _options = options;
        _clock = clock;
        _accessor = accessor;
    }

    private DbSet<PersonalAccessToken> Tokens
        => _database.Set<PersonalAccessToken>();

    private IQueryable<ServiceAccount> EnabledAccounts
        => _database.Set<ServiceAccount>().AsNoTracking().Where(account => account.IsEnabled);

    /// <summary>Omit abilities to grant all abilities. Pass an empty collection to grant none.</summary>
    /// <exception cref="InvalidOperationException">The shared database context has unsaved changes.</exception>
    public async Task<NewAccessToken> CreateTokenAsync(IPrincipalIdentity owner, string name, IEnumerable<string>? abilities = null,
        DateTimeOffset? expiresAt = null, CancellationToken cancellationToken = default)
    {
        var principal = PrincipalId.From<TUser>(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, PersonalAccessToken.MaxNameLength, nameof(name));
        var grants = PersonalAccessToken.ValidateAbilities(abilities);
        await ValidateOwnerAsync(principal, cancellationToken);

        var credential = TokenCredential.Generate(_options.TokenPrefix);
        var now = _clock.GetUtcNow().UtcDateTime;
        var token = new PersonalAccessToken(grants)
        {
            UserId = principal.UserId,
            ServiceAccountId = principal.ServiceAccountId,
            CreatedBy = _accessor.HttpContext?.RequestServices.GetRequiredService<Auth<TUser>>().Id(),
            Name = name,
            TokenHash = credential.Hash(),
            ExpiresAt = expiresAt?.UtcDateTime,
            CreatedAt = now,
            UpdatedAt = now
        };
        await _database.InsertAuthRecordAsync(token, "creating an API token", cancellationToken);

        return new NewAccessToken(token, credential.ForToken(token.Id));
    }

    // Keep empty collection expressions and string lists on the string overload.
    [OverloadResolutionPriority(-1)]
    public Task<NewAccessToken> CreateTokenAsync(IPrincipalIdentity owner, string name, IEnumerable<PermissionName> abilities,
        DateTimeOffset? expiresAt = null, CancellationToken cancellationToken = default)
        => CreateTokenAsync(owner, name, abilities.Select(permission => permission.Value), expiresAt, cancellationToken);

    public async Task<IReadOnlyList<PersonalAccessToken>> GetTokensAsync(IPrincipalIdentity owner, int page = 1, int pageSize = DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var owned = OwnedBy(owner);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, MaxPageSize);

        return await owned
            .AsNoTracking()
            .OrderByDescending(token => token.Id)
            .Skip(checked((page - 1) * pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> RevokeTokenAsync(IPrincipalIdentity owner, long id, CancellationToken cancellationToken = default)
        => await OwnedBy(owner).Where(token => token.Id == id).ExecuteDeleteAsync(cancellationToken) != 0;

    public Task<int> RevokeAllTokensAsync(IPrincipalIdentity owner, CancellationToken cancellationToken = default)
        => OwnedBy(owner).ExecuteDeleteAsync(cancellationToken);

    public async Task<bool> RevokeCurrentTokenAsync(CancellationToken cancellationToken = default)
        => ApiIdentity.CurrentToken(_accessor.HttpContext) is { } current &&
           await Tokens.Where(token => token.Id == current.Id && token.TokenHash == current.TokenHash).ExecuteDeleteAsync(cancellationToken) != 0;

    public Task<int> PruneExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var cutoff = Cutoff(now, _options.Expiration);

        return Tokens.Where(token => token.ExpiresAt <= now || token.CreatedAt <= cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    internal async Task<(PersonalAccessToken Token, ServiceAccount? Account)?> VerifyCredentialAsync(string bearer, CancellationToken cancellationToken)
    {
        if (TokenCredential.Parse(bearer) is not (var id, var credential))
        {
            return null;
        }

        var match = await Tokens.AsNoTracking()
            .Where(row => row.Id == id)
            .GroupJoin(EnabledAccounts, token => token.ServiceAccountId, account => (long?)account.Id,
                (token, accounts) => new { Token = token, Accounts = accounts })
            .SelectMany(row => row.Accounts.DefaultIfEmpty(), (row, account) => new { row.Token, Account = account })
            .SingleOrDefaultAsync(cancellationToken);

        if (match?.Token is not { OwnerId: not null } token || token.ServiceAccountId != match.Account?.Id)
        {
            return null;
        }

        var now = _clock.GetUtcNow().UtcDateTime;
        if (token.ExpiresAt <= now || token.CreatedAt <= Cutoff(now, _options.Expiration) || !credential.Matches(token.TokenHash))
        {
            return null;
        }

        return (token, match.Account);
    }

    internal async Task<PersonalAccessToken?> RecordUsageAsync(PersonalAccessToken token, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var verified = MatchingToken(token);
        var interval = _options.UsageUpdateInterval;

        // Recheck revocation after owner resolution even when no timestamp write is due.
        if (interval > TimeSpan.Zero && token.LastUsedAt is { } last && now - last < interval)
        {
            return await verified.AnyAsync(cancellationToken) ? token : null;
        }

        var cutoff = Cutoff(now, interval);
        var due = interval == TimeSpan.Zero
            ? verified.Where(row => row.LastUsedAt == null || row.LastUsedAt < now)
            : verified.Where(row => row.LastUsedAt == null || row.LastUsedAt <= cutoff);

        var updated = await due.ExecuteUpdateAsync(setters => setters
            .SetProperty(row => row.LastUsedAt, now)
            .SetProperty(row => row.UpdatedAt, row => row.UpdatedAt < now ? now : row.UpdatedAt), cancellationToken);

        if (updated == 0)
        {
            // A newer request may have won the update, or the token may have been revoked.
            return interval == TimeSpan.Zero
                ? await verified.SingleOrDefaultAsync(row => row.LastUsedAt >= now, cancellationToken)
                : await verified.SingleOrDefaultAsync(cancellationToken);
        }

        token.LastUsedAt = now;
        token.UpdatedAt = token.UpdatedAt < now ? now : token.UpdatedAt;

        return token;
    }

    private IQueryable<PersonalAccessToken> MatchingToken(PersonalAccessToken token)
    {
        var matches = Tokens.AsNoTracking().Where(row =>
            row.Id == token.Id && row.TokenHash == token.TokenHash &&
            row.UserId == token.UserId && row.ServiceAccountId == token.ServiceAccountId);

        if (token.ServiceAccountId is null)
        {
            return matches;
        }

        var enabled = EnabledAccounts;
        return matches.Where(row => enabled.Any(account => account.Id == row.ServiceAccountId));
    }

    private static DateTime? Cutoff(DateTime now, TimeSpan? interval)
        => interval is { } duration && duration.Ticks <= now.Ticks ? now - duration : null;

    private async Task ValidateOwnerAsync(PrincipalId owner, CancellationToken cancellationToken)
    {
        if (owner.UserId is long user && (user <= 0 || !await _database.Set<TUser>().AnyAsync(row => row.Id == user, cancellationToken)))
        {
            throw new ArgumentException("The token owner must be a saved user.", nameof(user));
        }

        if (owner.ServiceAccountId is long account && (account <= 0 || !await EnabledAccounts.AnyAsync(row => row.Id == account, cancellationToken)))
        {
            throw new ArgumentException("The token owner must be a saved, enabled service account.", nameof(account));
        }
    }

    private IQueryable<PersonalAccessToken> OwnedBy(IPrincipalIdentity owner)
    {
        var principal = PrincipalId.From<TUser>(owner);

        return Tokens.Where(token => token.UserId == principal.UserId && token.ServiceAccountId == principal.ServiceAccountId);
    }
}

using System.Runtime.CompilerServices;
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

    /// <summary>Omit abilities to grant all abilities. Pass an empty collection to grant none.</summary>
    /// <exception cref="InvalidOperationException">The shared database context has unsaved changes.</exception>
    public async Task<NewAccessToken> CreateTokenAsync(TUser user, string name, IEnumerable<string>? abilities = null,
        DateTimeOffset? expiresAt = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        var id = user.Id;
        if (id <= 0 || !await _database.Set<TUser>().AnyAsync(owner => owner.Id == id, cancellationToken))
        {
            throw new ArgumentException("The token owner must be a saved user.", nameof(user));
        }

        return await IssueAsync(id, null, name, abilities, expiresAt, cancellationToken);
    }

    public async Task<NewAccessToken> CreateTokenAsync(ServiceAccount account, string name, IEnumerable<string>? abilities = null,
        DateTimeOffset? expiresAt = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        var id = account.Id;
        if (id <= 0 || await FindEnabledAccountAsync(id, cancellationToken) is null)
        {
            throw new ArgumentException("The token owner must be a saved, enabled service account.", nameof(account));
        }

        return await IssueAsync(null, id, name, abilities, expiresAt, cancellationToken);
    }

    internal Task<ServiceAccount?> FindEnabledAccountAsync(long id, CancellationToken cancellationToken)
        => _database.Set<ServiceAccount>().AsNoTracking().SingleOrDefaultAsync(account => account.Id == id && account.IsEnabled, cancellationToken);

    // Keep empty collection expressions and string lists on the original overloads.
    [OverloadResolutionPriority(-1)]
    public Task<NewAccessToken> CreateTokenAsync(TUser user, string name, IEnumerable<PermissionName> abilities,
        DateTimeOffset? expiresAt = null, CancellationToken cancellationToken = default)
        => CreateTokenAsync(user, name, abilities.Select(permission => permission.Value), expiresAt, cancellationToken);

    [OverloadResolutionPriority(-1)]
    public Task<NewAccessToken> CreateTokenAsync(ServiceAccount account, string name, IEnumerable<PermissionName> abilities,
        DateTimeOffset? expiresAt = null, CancellationToken cancellationToken = default)
        => CreateTokenAsync(account, name, abilities.Select(permission => permission.Value), expiresAt, cancellationToken);

    private async Task<NewAccessToken> IssueAsync(long? userId, long? serviceAccountId, string name, IEnumerable<string>? abilities,
        DateTimeOffset? expiresAt, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, PersonalAccessToken.MaxNameLength, nameof(name));
        var grants = PersonalAccessToken.ValidateAbilities(abilities);
        var credential = TokenCredential.Generate(_options.TokenPrefix);
        var now = _clock.GetUtcNow().UtcDateTime;
        var token = new PersonalAccessToken
        {
            UserId = userId,
            ServiceAccountId = serviceAccountId,
            CreatedBy = _accessor.HttpContext?.RequestServices.GetRequiredService<Auth<TUser>>().Id(),
            Name = name,
            TokenHash = credential.Hash(),
            Abilities = grants,
            ExpiresAt = expiresAt?.UtcDateTime,
            CreatedAt = now,
            UpdatedAt = now
        };
        await SaveTokenAsync(token, cancellationToken);

        return new NewAccessToken(token, credential.ForToken(token.Id));
    }

    public Task<IReadOnlyList<PersonalAccessToken>> GetTokensAsync(TUser user, int page = 1, int pageSize = DefaultPageSize,
        CancellationToken cancellationToken = default)
        => GetPageAsync(OwnedBy(user), page, pageSize, cancellationToken);

    public Task<IReadOnlyList<PersonalAccessToken>> GetTokensAsync(ServiceAccount account, int page = 1, int pageSize = DefaultPageSize,
        CancellationToken cancellationToken = default)
        => GetPageAsync(OwnedBy(account), page, pageSize, cancellationToken);

    private static async Task<IReadOnlyList<PersonalAccessToken>> GetPageAsync(IQueryable<PersonalAccessToken> owned, int page, int pageSize,
        CancellationToken cancellationToken)
    {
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

    public async Task<bool> RevokeTokenAsync(TUser user, long id, CancellationToken cancellationToken = default)
        => await OwnedBy(user).Where(token => token.Id == id).ExecuteDeleteAsync(cancellationToken) != 0;

    public async Task<bool> RevokeTokenAsync(ServiceAccount account, long id, CancellationToken cancellationToken = default)
        => await OwnedBy(account).Where(token => token.Id == id).ExecuteDeleteAsync(cancellationToken) != 0;

    public Task<int> RevokeAllTokensAsync(TUser user, CancellationToken cancellationToken = default)
        => OwnedBy(user).ExecuteDeleteAsync(cancellationToken);

    public Task<int> RevokeAllTokensAsync(ServiceAccount account, CancellationToken cancellationToken = default)
        => OwnedBy(account).ExecuteDeleteAsync(cancellationToken);

    public async Task<bool> RevokeCurrentTokenAsync(CancellationToken cancellationToken = default)
        => ApiIdentity.CurrentToken(_accessor.HttpContext) is { } current &&
           await Tokens.Where(token => token.Id == current.Id && token.TokenHash == current.TokenHash).ExecuteDeleteAsync(cancellationToken) != 0;

    public Task<int> PruneExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var cutoff = CreationCutoff(now);

        return Tokens.Where(token => token.ExpiresAt <= now || token.CreatedAt <= cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    internal async Task<PersonalAccessToken?> VerifyCredentialAsync(string bearer, CancellationToken cancellationToken)
    {
        if (TokenCredential.Parse(bearer) is not (var id, var credential))
        {
            return null;
        }

        var token = await Tokens.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        var now = _clock.GetUtcNow().UtcDateTime;

        if (token is null || token.UserId.HasValue == token.ServiceAccountId.HasValue || token.ExpiresAt <= now || token.CreatedAt <= CreationCutoff(now))
        {
            return null;
        }

        return credential.Matches(token.TokenHash) ? token : null;
    }

    internal async Task<PersonalAccessToken?> RecordUsageAsync(PersonalAccessToken token, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var verified = Tokens.AsNoTracking().Where(row => row.Id == token.Id && row.TokenHash == token.TokenHash &&
            row.UserId == token.UserId && row.ServiceAccountId == token.ServiceAccountId);
        var updated = await verified
            .Where(row => row.LastUsedAt == null || row.LastUsedAt < now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.LastUsedAt, now)
                .SetProperty(row => row.UpdatedAt, row => row.UpdatedAt < now ? now : row.UpdatedAt), cancellationToken);

        if (updated == 0)
        {
            // A newer request may have won the update, or the token may have been revoked.
            return await verified.SingleOrDefaultAsync(row => row.LastUsedAt >= now, cancellationToken);
        }

        token.LastUsedAt = now;
        token.UpdatedAt = token.UpdatedAt < now ? now : token.UpdatedAt;

        return token;
    }

    private async Task SaveTokenAsync(PersonalAccessToken token, CancellationToken cancellationToken)
    {
        if (_database.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Save or discard pending database changes before creating an API token.");
        }

        var entry = Tokens.Add(token);

        try
        {
            await _database.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            entry.State = EntityState.Detached;
        }
    }

    private DateTime? CreationCutoff(DateTime now)
        => _options.Expiration is { } lifetime && lifetime.Ticks <= now.Ticks ? now - lifetime : null;

    private IQueryable<PersonalAccessToken> OwnedBy(TUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return Tokens.Where(token => token.UserId == user.Id && token.ServiceAccountId == null);
    }

    private IQueryable<PersonalAccessToken> OwnedBy(ServiceAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);

        return Tokens.Where(token => token.ServiceAccountId == account.Id && token.UserId == null);
    }
}

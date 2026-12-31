using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace LaraSharp.Auth;

public sealed class ApiTokens<TUser> where TUser : Authenticatable
{
    private const int DefaultPageSize = 25;
    private const int MaxPageSize = 100;
    private readonly DbContext _database;
    private readonly ApiTokenOptions _options;
    private readonly TimeProvider _clock;
    private readonly IHttpContextAccessor _accessor;

    internal ApiTokens(DbContext database, ApiTokenOptions options, TimeProvider clock, IHttpContextAccessor accessor)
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
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, PersonalAccessToken.MaxNameLength, nameof(name));
        var grants = PersonalAccessToken.ValidateAbilities(abilities);

        if (user.Id <= 0 || !await _database.Set<TUser>().AnyAsync(owner => owner.Id == user.Id, cancellationToken))
        {
            throw new ArgumentException("The token owner must be a saved user.", nameof(user));
        }

        var credential = TokenCredential.Generate(_options.TokenPrefix);
        var now = _clock.GetUtcNow().UtcDateTime;
        var token = new PersonalAccessToken
        {
            UserId = user.Id,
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

    public async Task<IReadOnlyList<PersonalAccessToken>> GetTokensAsync(TUser user, int page = 1, int pageSize = DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, MaxPageSize);

        return await OwnedBy(user)
            .AsNoTracking()
            .OrderByDescending(token => token.Id)
            .Skip(checked((page - 1) * pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> RevokeTokenAsync(TUser user, long id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        return RevokeAsync(user.Id, id, cancellationToken);
    }

    public Task<int> RevokeAllTokensAsync(TUser user, CancellationToken cancellationToken = default)
        => OwnedBy(user).ExecuteDeleteAsync(cancellationToken);

    public async Task<bool> RevokeCurrentTokenAsync(CancellationToken cancellationToken = default)
        => ApiIdentity.CurrentToken(_accessor.HttpContext) is { } current &&
           await RevokeAsync(current.UserId, current.Id, cancellationToken);

    public Task<int> PruneExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var cutoff = CreationCutoff(now);

        return Tokens.Where(token => token.ExpiresAt <= now || token.CreatedAt <= cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    internal async Task<PersonalAccessToken?> AuthenticateAsync(string bearer, CancellationToken cancellationToken)
    {
        if (TokenCredential.Parse(bearer) is not (var id, var credential))
        {
            return null;
        }

        var token = await Tokens.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        var now = _clock.GetUtcNow().UtcDateTime;

        if (token is null || token.ExpiresAt <= now || token.CreatedAt <= CreationCutoff(now))
        {
            return null;
        }

        if (!credential.Matches(token.TokenHash))
        {
            return null;
        }

        return await RecordUsageAsync(token, now, cancellationToken);
    }

    private async Task<PersonalAccessToken?> RecordUsageAsync(PersonalAccessToken token, DateTime now, CancellationToken cancellationToken)
    {
        var verified = Tokens.AsNoTracking().Where(row => row.Id == token.Id && row.TokenHash == token.TokenHash);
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

        return Tokens.Where(token => token.UserId == user.Id);
    }

    private async Task<bool> RevokeAsync(long userId, long id, CancellationToken cancellationToken)
        => await Tokens.Where(token => token.UserId == userId && token.Id == id).ExecuteDeleteAsync(cancellationToken) != 0;
}

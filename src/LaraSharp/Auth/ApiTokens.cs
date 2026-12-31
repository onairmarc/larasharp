using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace LaraSharp.Auth;

public sealed class ApiTokens<TUser> where TUser : Authenticatable
{
    private const int SecretHexLength = 64;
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

    private DbSet<PersonalAccessToken> Tokens => _database.Set<PersonalAccessToken>();

    /// <summary>Omit abilities to grant all abilities. Pass an empty collection to grant none.</summary>
    public async Task<NewAccessToken> CreateTokenAsync(TUser user, string name, IEnumerable<string>? abilities = null,
        DateTimeOffset? expiresAt = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, PersonalAccessToken.MaxNameLength, nameof(name));
        var grants = abilities?.ToArray() ?? [PersonalAccessToken.AllAbilities];
        if (grants.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Abilities must have nonblank names.", nameof(abilities));
        }

        if (user.Id <= 0 || !await _database.Set<TUser>().AnyAsync(owner => owner.Id == user.Id, cancellationToken))
        {
            throw new ArgumentException("The token owner must be a saved user.", nameof(user));
        }

        var secret = _options.TokenPrefix + RandomNumberGenerator.GetHexString(SecretHexLength);
        var now = _clock.GetUtcNow().UtcDateTime;
        var token = new PersonalAccessToken
        {
            UserId = user.Id,
            Name = name,
            TokenHash = Convert.ToHexStringLower(Hash(secret)),
            Abilities = Array.AsReadOnly(grants),
            ExpiresAt = expiresAt?.UtcDateTime,
            CreatedAt = now,
            UpdatedAt = now
        };
        var entry = Tokens.Add(token);
        try
        {
            await _database.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            entry.State = EntityState.Detached;
        }

        return new NewAccessToken(token, FormattableString.Invariant($"{token.Id}|{secret}"));
    }

    public async Task<IReadOnlyList<PersonalAccessToken>> GetTokensAsync(TUser user, int page = 1, int pageSize = DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, MaxPageSize);

        return await OwnedBy(user).AsNoTracking().OrderByDescending(token => token.Id)
            .Skip(checked((page - 1) * pageSize)).Take(pageSize).ToListAsync(cancellationToken);
    }

    public async Task<bool> RevokeTokenAsync(TUser user, long id, CancellationToken cancellationToken = default)
        => await OwnedBy(user).Where(token => token.Id == id).ExecuteDeleteAsync(cancellationToken) != 0;

    public Task<int> RevokeAllTokensAsync(TUser user, CancellationToken cancellationToken = default)
        => OwnedBy(user).ExecuteDeleteAsync(cancellationToken);

    public async Task<bool> RevokeCurrentTokenAsync(CancellationToken cancellationToken = default)
        => ApiIdentity.CurrentToken(_accessor.HttpContext) is { } current &&
           await Tokens.Where(token => token.Id == current.Id && token.UserId == current.UserId).ExecuteDeleteAsync(cancellationToken) != 0;

    public Task<int> PruneExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var cutoff = CreationCutoff(now);

        return Tokens.Where(token => token.ExpiresAt <= now || token.CreatedAt <= cutoff).ExecuteDeleteAsync(cancellationToken);
    }

    internal async Task<PersonalAccessToken?> AuthenticateAsync(string credential, CancellationToken cancellationToken)
    {
        var separator = credential.IndexOf('|');
        if (separator <= 0 || separator == credential.Length - 1 || credential[0] == '0' ||
            credential.AsSpan(0, separator).ContainsAnyExceptInRange('0', '9') ||
            !long.TryParse(credential.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
        {
            return null;
        }

        var match = Tokens.Where(token => token.Id == id);
        var token = await match.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var now = _clock.GetUtcNow().UtcDateTime;
        if (token is null || token.ExpiresAt <= now || token.CreatedAt <= CreationCutoff(now) ||
            !MatchesSecret(token.TokenHash, credential[(separator + 1)..]))
        {
            return null;
        }

        // A concurrent revocation can remove the row after the credential check.
        var updated = await match.Where(row => row.TokenHash == token.TokenHash)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.LastUsedAt, now).SetProperty(row => row.UpdatedAt, now), cancellationToken);
        if (updated == 0)
        {
            return null;
        }

        token.LastUsedAt = now;
        token.UpdatedAt = now;

        return token;
    }

    private IQueryable<PersonalAccessToken> OwnedBy(TUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return Tokens.Where(token => token.UserId == user.Id);
    }

    private DateTime? CreationCutoff(DateTime now)
        => _options.Expiration is { } lifetime && lifetime.Ticks <= now.Ticks ? now - lifetime : null;

    private static bool MatchesSecret(string hash, string secret)
    {
        Span<byte> expected = stackalloc byte[SHA256.HashSizeInBytes];

        return hash.Length == PersonalAccessToken.HashLength &&
               Convert.FromHexString(hash, expected, out _, out _) == System.Buffers.OperationStatus.Done &&
               CryptographicOperations.FixedTimeEquals(expected, Hash(secret));
    }

    private static byte[] Hash(string secret)
        => SHA256.HashData(Encoding.UTF8.GetBytes(secret));
}

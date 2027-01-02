using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace LaraSharp.Auth;

internal sealed class UserStore<TUser>(DbContext db) :
    IUserPasswordStore<TUser>,
    IUserEmailStore<TUser>,
    IUserSecurityStampStore<TUser>,
    IUserLockoutStore<TUser>
    where TUser : Authenticatable
{
    private const int SqliteConstraintUnique = 2067;
    private object?[]? _lastLookupKey;
    private bool _disposed;

    public Task<TUser?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        return db.Set<TUser>().SingleOrDefaultAsync(user => user.NormalizedEmail == normalizedEmail, cancellationToken);
    }

    public Task<string?> GetEmailAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        return Task.FromResult<string?>(user.Email);
    }

    public Task SetEmailAsync(TUser user, string? email, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        if (user.Email != email)
        {
            user.EmailVerifiedAt = null;
            user.Email = email ?? string.Empty;
        }

        return Task.CompletedTask;
    }

    public Task<string?> GetNormalizedEmailAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        return Task.FromResult<string?>(user.NormalizedEmail);
    }

    public Task SetNormalizedEmailAsync(TUser user, string? normalizedEmail, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        user.NormalizedEmail = normalizedEmail ?? string.Empty;

        return Task.CompletedTask;
    }

    public Task<bool> GetEmailConfirmedAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        return Task.FromResult(user.EmailVerifiedAt.HasValue);
    }

    public Task SetEmailConfirmedAsync(TUser user, bool confirmed, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        user.EmailVerifiedAt = confirmed ? user.EmailVerifiedAt ?? DateTime.UtcNow : null;

        return Task.CompletedTask;
    }

    public Task<DateTimeOffset?> GetLockoutEndDateAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        return Task.FromResult<DateTimeOffset?>(user.LockoutEnd);
    }

    public Task SetLockoutEndDateAsync(TUser user, DateTimeOffset? lockoutEnd, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        user.LockoutEnd = lockoutEnd?.UtcDateTime;

        return Task.CompletedTask;
    }

    public Task<int> IncrementAccessFailedCountAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        user.AccessFailedCount++;

        return Task.FromResult(user.AccessFailedCount);
    }

    public Task ResetAccessFailedCountAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        user.AccessFailedCount = 0;

        return Task.CompletedTask;
    }

    public Task<int> GetAccessFailedCountAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        return Task.FromResult(user.AccessFailedCount);
    }

    public Task<bool> GetLockoutEnabledAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        return Task.FromResult(user.LockoutEnabled);
    }

    public Task SetLockoutEnabledAsync(TUser user, bool enabled, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        user.LockoutEnabled = enabled;

        return Task.CompletedTask;
    }

    public void Dispose()
        => _disposed = true;

    public Task<string> GetUserIdAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        return Task.FromResult(user.Id.ToString(CultureInfo.InvariantCulture));
    }

    internal async Task<bool> MatchesStampAsync(string? userId, string? stamp, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        if (stamp is null || !long.TryParse(userId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            return false;
        }

        // Compare in .NET so a case-insensitive database collation cannot admit a different stamp.
        var stored = await db.Set<TUser>().Where(user => user.Id == id)
            .Select(user => user.SecurityStamp).SingleOrDefaultAsync(cancellationToken);
        return stored == stamp;
    }

    public Task<TUser?> FindByIdAsync(string userId, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        if (!long.TryParse(userId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            return Task.FromResult<TUser?>(null);
        }

        // Cookie validation and UserAsync often look up the same ID. Let EF own the tracked user.
        var key = _lastLookupKey;
        if (key is not [long previousId] || previousId != id)
        {
            key = [id];
            _lastLookupKey = key;
        }

        return db.Set<TUser>().FindAsync(key, cancellationToken).AsTask();
    }

    public Task<IdentityResult> CreateAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        db.Entry(user).State = EntityState.Added;

        return SaveAsync(user, cancellationToken);
    }

    public Task<IdentityResult> UpdateAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        // Attach before rotating the stamp so EF compares the original value for detached users.
        db.Entry(user).State = EntityState.Modified;
        user.ConcurrencyStamp = Guid.NewGuid().ToString();

        return SaveAsync(user, cancellationToken);
    }

    public Task<IdentityResult> DeleteAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        db.Entry(user).State = EntityState.Deleted;

        return SaveAsync(user, cancellationToken);
    }

    public Task<TUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
        => FindByEmailAsync(normalizedUserName, cancellationToken);

    public Task<string?> GetUserNameAsync(TUser user, CancellationToken cancellationToken)
        => GetEmailAsync(user, cancellationToken);

    public Task SetUserNameAsync(TUser user, string? userName, CancellationToken cancellationToken)
        => SetEmailAsync(user, userName, cancellationToken);

    public Task<string?> GetNormalizedUserNameAsync(TUser user, CancellationToken cancellationToken)
        => GetNormalizedEmailAsync(user, cancellationToken);

    public Task SetNormalizedUserNameAsync(TUser user, string? normalizedName, CancellationToken cancellationToken)
        => SetNormalizedEmailAsync(user, normalizedName, cancellationToken);

    public Task<string?> GetPasswordHashAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        return Task.FromResult(user.PasswordHash);
    }

    public Task SetPasswordHashAsync(TUser user, string? passwordHash, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        user.PasswordHash = passwordHash;

        return Task.CompletedTask;
    }

    public Task<bool> HasPasswordAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        return Task.FromResult(!string.IsNullOrEmpty(user.PasswordHash));
    }

    public Task<string?> GetSecurityStampAsync(TUser user, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);

        return Task.FromResult<string?>(user.SecurityStamp);
    }

    public Task SetSecurityStampAsync(TUser user, string stamp, CancellationToken cancellationToken)
    {
        CheckOperation(cancellationToken);
        user.SecurityStamp = stamp;

        return Task.CompletedTask;
    }

    private void CheckOperation(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private async Task<IdentityResult> SaveAsync(TUser user, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);

            return IdentityResult.Success;
        }
        catch (DbUpdateConcurrencyException error) when (error.Entries.Any(entry => ReferenceEquals(entry.Entity, user)))
        {
            db.Entry(user).State = EntityState.Detached;

            return IdentityResult.Failed(new IdentityErrorDescriber().ConcurrencyFailure());
        }
        catch (DbUpdateException error) when (error.Entries.Any(entry => ReferenceEquals(entry.Entity, user)) &&
                                              error.InnerException is SqliteException { SqliteExtendedErrorCode: SqliteConstraintUnique }
                                                  or MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry })
        {
            var entry = db.Entry(user);

            if (entry.State == EntityState.Modified)
            {
                user.ConcurrencyStamp = entry.Property(account => account.ConcurrencyStamp).OriginalValue;
            }

            entry.State = EntityState.Detached;

            if (!await db.Set<TUser>().AnyAsync(other => other.NormalizedEmail == user.NormalizedEmail && other.Id != user.Id, cancellationToken))
            {
                throw;
            }

            return IdentityResult.Failed(new IdentityErrorDescriber().DuplicateEmail(user.Email));
        }
    }
}

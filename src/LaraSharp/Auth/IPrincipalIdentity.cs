namespace LaraSharp.Auth;

public interface IPrincipalIdentity
{
    long Id { get; }
}

/// <summary>User and service account IDs belong to separate sequences.</summary>
public readonly record struct PrincipalId(long Id, bool IsServiceAccount = false)
{
    internal long? UserId
        => IsServiceAccount ? null : Id;

    internal long? ServiceAccountId
        => IsServiceAccount ? Id : null;

    internal static PrincipalId From<TUser>(IPrincipalIdentity owner) where TUser : Authenticatable
        => owner switch
        {
            TUser user => new(user.Id),
            ServiceAccount account => new(account.Id, IsServiceAccount: true),
            null => throw new ArgumentNullException(nameof(owner)),
            _ => throw new ArgumentException($"Expected {typeof(TUser).Name} or a service account.", nameof(owner))
        };
}
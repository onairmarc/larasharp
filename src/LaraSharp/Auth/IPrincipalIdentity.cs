namespace LaraSharp.Auth;

public interface IPrincipalIdentity
{
    long Id { get; }
}

/// <summary>User and service account IDs belong to separate sequences.</summary>
public readonly record struct PrincipalId(long Id, bool IsServiceAccount = false);

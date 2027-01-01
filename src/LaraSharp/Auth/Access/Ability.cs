using LaraSharp.Auth.RBAC;

namespace LaraSharp.Auth.Access;

public enum Ability
{
    ViewAny,
    View,
    Create,
    Update,
    Delete,
    Restore,
    ForceDelete
}

public sealed record AbilityName
{
    public AbilityName(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value;
    }

    public string Value { get; }

    public static implicit operator AbilityName(string value)
        => new(value);

    public static implicit operator AbilityName(Enum value)
        => new(RBACNameAttribute.Resolve(value));

    public override string ToString()
        => Value;
}
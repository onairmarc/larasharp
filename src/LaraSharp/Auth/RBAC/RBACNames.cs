using System.Reflection;

namespace LaraSharp.Auth.RBAC;

public readonly record struct RoleName
{
    private readonly string? _value;

    public RoleName(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        _value = value;
    }

    public string Value => _value ?? throw new InvalidOperationException("A role name is required.");

    public static implicit operator RoleName(string value) => new(value);

    public static implicit operator RoleName(Enum value) => new(RBACNameAttribute.Resolve(value));

    public override string ToString() => Value;
}

public readonly record struct PermissionName
{
    private readonly string? _value;

    public PermissionName(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        _value = value;
    }

    public string Value => _value ?? throw new InvalidOperationException("A permission name is required.");

    public static implicit operator PermissionName(string value) => new(value);

    public static implicit operator PermissionName(Enum value) => new(RBACNameAttribute.Resolve(value));

    public override string ToString() => Value;
}

/// <summary>Sets a persisted role or permission name that survives renaming the enum member.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class RBACNameAttribute(string name) : Attribute
{
    public string Name { get; } = name;

    internal static string Resolve(Enum value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var members = value.GetType().GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => value.Equals(field.GetValue(null)))
            .ToArray();
        if (members.Length != 1)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Use a declared enum member without aliases.");
        }

        var member = members[0];
        return member.GetCustomAttribute<RBACNameAttribute>() is { } attribute ? attribute.Name : member.Name;
    }
}

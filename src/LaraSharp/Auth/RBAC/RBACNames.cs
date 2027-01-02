using System.Reflection;
using System.Runtime.CompilerServices;

namespace LaraSharp.Auth.RBAC;

internal static class RBACNames
{
    internal static void Validate(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        // MySQL's utf8mb4_bin ignores trailing spaces when comparing unique names.
        if (value.EndsWith(' '))
        {
            throw new ArgumentException("Role and permission names can't end in a space.", nameof(value));
        }
    }
}

public readonly record struct RoleName
{
    private readonly string? _value;

    public RoleName(string value)
    {
        RBACNames.Validate(value);
        _value = value;
    }

    public string Value
        => _value ?? throw new InvalidOperationException("A role name is required.");

    public static implicit operator RoleName(string value)
        => new(value);

    public static implicit operator RoleName(Enum value)
        => new(RBACNameAttribute.Resolve(value));

    public override string ToString()
        => Value;
}

public readonly record struct PermissionName
{
    private readonly string? _value;

    public PermissionName(string value)
    {
        RBACNames.Validate(value);
        _value = value;
    }

    public string Value
        => _value ?? throw new InvalidOperationException("A permission name is required.");

    public static implicit operator PermissionName(string value)
        => new(value);

    public static implicit operator PermissionName(Enum value)
        => new(RBACNameAttribute.Resolve(value));

    public override string ToString()
        => Value;
}

/// <summary>Sets a persisted role or permission name that survives renaming the enum member.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class RBACNameAttribute(string name) : Attribute
{
    private static readonly ConditionalWeakTable<Type, Dictionary<Enum, string>> Names = new();

    public string Name { get; } = name;

    internal static string Resolve(Enum value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var names = Names.GetValue(value.GetType(), BuildNames);
        return names.TryGetValue(value, out var resolved)
            ? resolved
            : throw new ArgumentOutOfRangeException(nameof(value), value, "Use a declared enum member without aliases.");
    }

    private static Dictionary<Enum, string> BuildNames(Type type)
    {
        // Omit every member with an ambiguous value, including the first declaration.
        return type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .GroupBy(member => (Enum)member.GetValue(null)!)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => NameOf(group.Single()));

        static string NameOf(FieldInfo member)
            => member.GetCustomAttribute<RBACNameAttribute>() is { } attribute ? attribute.Name : member.Name;
    }
}

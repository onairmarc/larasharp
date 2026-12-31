using Microsoft.CodeAnalysis;

namespace LaraSharp.Generators;

internal static class GeneratedTypeEligibility
{
    internal static string? UnsupportedReason(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.Arity != 0)
            {
                return "open generic types are not supported";
            }

            if (current.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal ||
                current.IsFileLocal)
            {
                return "the type is inaccessible from assembly-level code";
            }
        }

        return null;
    }
}

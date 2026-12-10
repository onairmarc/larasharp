using System.Reflection;
using FluentMigrator.Runner.Constraints;

namespace Laravel.Database.Internal;

internal sealed class LaravelMigrationConstraintAttribute() : MigrationConstraintAttribute(Evaluate)
{
    // The native runner reads Migration immediately before reflecting on its runtime type.
    private static readonly AsyncLocal<Type?> CurrentType = new();

    internal static void Select(Type type) => CurrentType.Value = type;

    private static bool Evaluate(MigrationConstraintContext context)
    {
        var type = CurrentType.Value
                   ?? throw new InvalidOperationException("The original migration type was not selected for constraint evaluation.");
        CurrentType.Value = null;

        return type.GetCustomAttributes().OfType<MigrationConstraintAttribute>()
            .All(constraint => constraint.ShouldRun(context));
    }
}

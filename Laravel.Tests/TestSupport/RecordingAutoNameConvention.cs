using FluentMigrator.Expressions;
using FluentMigrator.Runner.Conventions;

namespace Laravel.Tests.TestSupport;

internal sealed class RecordingAutoNameConvention : IAutoNameConvention
{
    public Type? MigrationType { get; private set; }

    public IAutoNameExpression Apply(IAutoNameExpression expression)
    {
        MigrationType = expression.MigrationType;
        expression.AutoNames = ["Scripts.Up.20261210005_AutomaticOwnedScript_Generic.sql"];

        return expression;
    }
}

using FluentMigrator.Expressions;
using FluentMigrator.Runner.Conventions;

namespace Laravel.Database.Internal;

internal sealed class LaravelConventionSet : IConventionSet, IDisposable, IAsyncDisposable
{
    private readonly IConventionSet _inner;
    private readonly bool _ownsInner;

    public LaravelConventionSet(IConventionSet inner, bool ownsInner)
    {
        _inner = inner;
        _ownsInner = ownsInner;
        AutoNameConventions = inner.AutoNameConventions.Select(convention =>
            convention.GetType() == typeof(DefaultAutoNameConvention)
                ? new LaravelAutoNameConvention(convention)
                : convention).ToList();
    }

    public IRootPathConvention RootPathConvention => _inner.RootPathConvention;

    public DefaultSchemaConvention SchemaConvention => _inner.SchemaConvention;

    public IList<IColumnsConvention> ColumnsConventions => _inner.ColumnsConventions;

    public IList<IConstraintConvention> ConstraintConventions => _inner.ConstraintConventions;

    public IList<IForeignKeyConvention> ForeignKeyConventions => _inner.ForeignKeyConventions;

    public IList<IIndexConvention> IndexConventions => _inner.IndexConventions;

    public IList<ISequenceConvention> SequenceConventions => _inner.SequenceConventions;

    public IList<IAutoNameConvention> AutoNameConventions { get; }

    public void Dispose()
    {
        if (!_ownsInner)
            return;
        if (_inner is IDisposable disposable)
            disposable.Dispose();
        else if (_inner is IAsyncDisposable)
            throw new InvalidOperationException("The convention set requires asynchronous disposal.");
    }

    public async ValueTask DisposeAsync()
    {
        if (!_ownsInner)
            return;
        if (_inner is IAsyncDisposable asyncDisposable)
            await asyncDisposable.DisposeAsync();
        else if (_inner is IDisposable disposable)
            disposable.Dispose();
    }

    private sealed class LaravelAutoNameConvention(IAutoNameConvention inner) : IAutoNameConvention
    {
        public IAutoNameExpression Apply(IAutoNameExpression expression)
        {
            if (expression is not AutomaticScriptExpression script)
                return inner.Apply(expression);

            script.AutoNames = script.DatabaseNames.Append("Generic")
                .Select(database => $"Scripts.{script.Direction}.{script.Version}_{script.MigrationType.Name}_{database}.sql").ToList();

            return script;
        }
    }
}

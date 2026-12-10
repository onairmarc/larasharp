using FluentMigrator;
using FluentMigrator.Infrastructure;

namespace Laravel.Database.Internal;

internal sealed class LaravelNamedMigrationInfo(IMigrationInfo inner, Type type) : IMigrationInfo
{
    public long Version => inner.Version;

    public string Description => inner.Description;

    public TransactionBehavior TransactionBehavior => inner.TransactionBehavior;

    public IMigration Migration
    {
        get
        {
            var migration = inner.Migration;
            LaravelMigrationConstraintAttribute.Select(type);
            return migration;
        }
    }

    public bool IsBreakingChange => inner.IsBreakingChange;

    public object Trait(string name) => inner.Trait(name);

    public bool HasTrait(string name) => inner.HasTrait(name);

    public string GetName() => $"{Version}: {type.Name}";
}

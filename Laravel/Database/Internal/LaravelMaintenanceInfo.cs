using FluentMigrator;
using FluentMigrator.Infrastructure;

namespace Laravel.Database.Internal;

internal sealed class LaravelMaintenanceInfo(IMigration migration, TransactionBehavior behavior, Type type)
    : NonAttributedMigrationToMigrationInfoAdapter(migration, behavior), IMigrationInfo
{
    string IMigrationInfo.GetName() => type.Name;
}

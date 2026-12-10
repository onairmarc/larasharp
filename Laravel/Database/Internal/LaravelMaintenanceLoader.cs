using System.Reflection;
using FluentMigrator;
using FluentMigrator.Infrastructure;
using FluentMigrator.Runner;
using FluentMigrator.Runner.Initialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Laravel.Database.Internal;

internal sealed class LaravelMaintenanceLoader(
    LaravelMigrationCatalog catalog,
    IServiceProvider services,
    MigrationFailureTracker tracker,
    IOptions<RunnerOptions> options,
    IOptions<TypeFilterOptions> filters) : IMaintenanceLoader
{
    public IList<IMigrationInfo> LoadMaintenance(FluentMigrator.MigrationStage stage)
    {
        return catalog.Declarations
            .Select(type => (Type: type, Metadata: type.GetCustomAttribute<MigrationMaintenanceAttribute>()))
            .Where(item => item.Metadata is not null && (int)item.Metadata.Stage == (int)stage)
            .Where(item => MigrationNamespaceFilter.Matches(item.Type, filters.Value))
            .Where(item => MigrationTagFilter.Matches(item.Type, options.Value.Tags ?? [], options.Value.IncludeUntaggedMaintenances))
            .OrderBy(item => item.Type.Name)
            .Select(item =>
            {
                var behavior = item.Metadata!.TransactionBehavior switch
                {
                    MigrationTransactionBehavior.Default => TransactionBehavior.Default,
                    MigrationTransactionBehavior.None => TransactionBehavior.None,
                    _ => throw new InvalidOperationException($"Maintenance {item.Type.FullName} has an invalid transaction behavior.")
                };
                var migration = (Migration)services.GetRequiredService(item.Type);
                var adapter = new LaravelMigrationAdapter(migration, tracker, new MigrationFailureContext(-1, null, null));

                return (IMigrationInfo)new LaravelMaintenanceInfo(adapter, behavior, item.Type);
            }).ToList();
    }

}

using System.Reflection;
using FluentMigrator.Runner;
using FluentMigrator.Runner.Initialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Laravel.Database.Internal;

internal sealed class LaravelProfileLoader(
    LaravelMigrationCatalog catalog,
    IServiceProvider services,
    MigrationFailureTracker tracker,
    IOptions<RunnerOptions> options) : IProfileLoader
{
    public void ApplyProfiles(IMigrationRunner runner)
    {
        var profile = options.Value.Profile;
        if (string.IsNullOrEmpty(profile))
            return;

        foreach (var type in catalog.Declarations.Where(type => type.GetCustomAttribute<MigrationProfileAttribute>()?.Name == profile))
        {
            var migration = (Migration)services.GetRequiredService(type);
            runner.Up(new LaravelMigrationAdapter(migration, tracker, new MigrationFailureContext(-1, null, null)));
        }
    }
}

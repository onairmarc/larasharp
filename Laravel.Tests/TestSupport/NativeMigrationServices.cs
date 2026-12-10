using FluentMigrator.Runner;
using FluentMigrator.Runner.Initialization;
using Laravel.Database;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Tests.TestSupport;

internal static class NativeMigrationServices
{
    public static ServiceProvider Create(string connectionString, params Type[] types)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        Register(services, connectionString, types);
        services.AddSingleton<MigrationCoordinator>();

        return services.BuildServiceProvider();
    }

    public static void Register(IServiceCollection services, string connectionString, params Type[] types)
    {
        services.AddFluentMigratorCore().ConfigureRunner(runner => runner.AddSQLite().WithGlobalConnectionString(connectionString));
        AddMigrations(services, types);
    }

    public static void AddMigrations(IServiceCollection services, params Type[] types) =>
        services.AddSingleton<IMigrationSourceItem>(new MigrationSource(types));

    private sealed class MigrationSource(Type[] types) : IMigrationSourceItem
    {
        public IEnumerable<Type> MigrationTypeCandidates => types;
    }
}

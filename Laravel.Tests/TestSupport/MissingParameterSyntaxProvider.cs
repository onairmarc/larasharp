using FluentMigrator.Runner;
using Laravel.Database;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Tests.TestSupport;

internal sealed class MissingParameterSyntaxProvider : IMigrationProvider
{
    public void Configure(IServiceCollection services, string connectionString) =>
        services.AddFluentMigratorCore().ConfigureRunner(runner => runner.AddSQLite().WithGlobalConnectionString(connectionString));
}

using FluentMigrator.Runner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.Sqlite;

namespace Laravel.Database;

public sealed class SqliteMigrationProvider : IMigrationProvider
{
    public void Configure(IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddFluentMigratorCore().ConfigureRunner(runner =>
            runner.AddSQLite().WithGlobalConnectionString(connectionString));
        services.AddSingleton<IMigrationUniqueViolationDetector, SqliteUniqueViolationDetector>();
        services.AddSingleton<IMigrationParameterSyntax, SqliteParameterSyntax>();
    }

    private sealed class SqliteUniqueViolationDetector : IMigrationUniqueViolationDetector
    {
        public bool IsUniqueViolation(Exception error) =>
            error is SqliteException { SqliteExtendedErrorCode: 1555 or 2067 };
    }

    private sealed class SqliteParameterSyntax : IMigrationParameterSyntax
    {
        public string ParameterName(int index) => $"p{index}";

        public string Placeholder(int index) => $"@p{index}";
    }
}

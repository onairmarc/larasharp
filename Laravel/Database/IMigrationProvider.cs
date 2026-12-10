using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Database;

public interface IMigrationProvider
{
    void Configure(IServiceCollection services, string connectionString);
}

public interface IMigrationUniqueViolationDetector
{
    bool IsUniqueViolation(Exception error);
}

public interface IMigrationParameterSyntax
{
    string ParameterName(int index);

    string Placeholder(int index);
}

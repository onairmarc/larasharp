using Laravel.Database;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Tests.TestSupport;

internal sealed class FailingMigrationProvider(Exception error) : IMigrationProvider
{
    public void Configure(IServiceCollection services, string connectionString)
    {
        services.AddSingleton(this);
        throw error;
    }
}

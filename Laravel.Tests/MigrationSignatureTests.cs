using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class MigrationSignatureTests
{
    [Fact]
    public void PublicDatabaseContracts_DoNotExposeFluentMigratorTypes()
    {
        var contracts = typeof(Migration).Assembly.GetExportedTypes()
            .Where(type => type.Namespace == "Laravel.Database");
        var signatures = contracts.SelectMany(MigrationSignatureTypes.PublicSignatures)
            .SelectMany(MigrationSignatureTypes.Expand);

        Assert.DoesNotContain(signatures, type => type.Namespace?.StartsWith("FluentMigrator", StringComparison.Ordinal) == true);
    }
}

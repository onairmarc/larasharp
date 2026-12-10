namespace Laravel.Database;

public sealed record MigrationPackageRegistration(string PackageId, IReadOnlyList<Type> MigrationTypes);

public interface IMigrationDiscoveryProvider
{
    IEnumerable<MigrationPackageRegistration> Discover();
}

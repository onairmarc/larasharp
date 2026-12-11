using System.Reflection;

namespace Laravel.Database;

public sealed record MigrationSource(long Version, Assembly Assembly, string Name, string? Source = null);

public interface IMigrationSourceCatalog
{
    IReadOnlyList<MigrationSourceText> Sources { get; }
}

public sealed record MigrationSourceText(long Version, string TypeName, string Source);

public sealed record MigrationSourceRegistration(string PackageId, IReadOnlyList<MigrationSource> Sources);

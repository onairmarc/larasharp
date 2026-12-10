using System.Reflection;

namespace Laravel.Database;

public sealed record MigrationSource(long Version, string MigrationId, Assembly ResourceAssembly, string ResourceName);

public sealed record MigrationSourceRegistration(string PackageId, IReadOnlyList<MigrationSource> Sources);

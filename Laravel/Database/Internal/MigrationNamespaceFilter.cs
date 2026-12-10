using FluentMigrator.Runner.Initialization;

namespace Laravel.Database.Internal;

internal static class MigrationNamespaceFilter
{
    public static bool Matches(Type type, TypeFilterOptions filter) =>
        string.IsNullOrEmpty(filter.Namespace) ||
        type.Namespace == filter.Namespace ||
        filter.NestedNamespaces && type.Namespace?.StartsWith(filter.Namespace + ".", StringComparison.Ordinal) == true;
}

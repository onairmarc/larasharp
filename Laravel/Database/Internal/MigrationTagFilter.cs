using System.Reflection;

namespace Laravel.Database.Internal;

internal static class MigrationTagFilter
{
    internal static bool Matches(Type type, string[] requestedTags, bool includeUntagged)
    {
        var attributes = type.GetCustomAttributes<MigrationTagsAttribute>(true)
            .Concat(type.GetInterfaces().SelectMany(item => item.GetCustomAttributes<MigrationTagsAttribute>(true)))
            .Distinct()
            .ToArray();

        if (requestedTags.Length == 0)
            return attributes.Length == 0;

        if (attributes.Length == 0)
            return includeUntagged;

        var allTags = attributes.Where(attribute => attribute.Behavior == MigrationTagBehavior.RequireAll)
            .SelectMany(attribute => attribute.Tags).ToArray();
        var anyTags = attributes.Where(attribute => attribute.Behavior == MigrationTagBehavior.RequireAny)
            .SelectMany(attribute => attribute.Tags).ToArray();

        return allTags.Length != 0 && requestedTags.All(allTags.Contains) ||
               anyTags.Length != 0 && requestedTags.Any(anyTags.Contains);
    }
}

using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Database;

public static class MigrationServiceCollectionExtensions
{
    public static IServiceCollection AddPackageMigrations(this IServiceCollection services, params Type[] migrationTypes)
    {
        ArgumentNullException.ThrowIfNull(services);
        ValidateTypes(migrationTypes);

        var assembly = migrationTypes[0].Assembly;
        if (migrationTypes.Any(type => type.Assembly != assembly))
            throw new ArgumentException("Package migrations must belong to one assembly when no package ID is supplied.", nameof(migrationTypes));

        var packageId = assembly.GetName().Name?.ToLowerInvariant()
                        ?? throw new ArgumentException("The migration assembly must have a name.", nameof(migrationTypes));
        return services.AddPackageMigrations(packageId, migrationTypes);
    }

    public static IServiceCollection AddPackageMigrations(this IServiceCollection services, string packageId, params Type[] migrationTypes)
    {
        ArgumentNullException.ThrowIfNull(services);
        ValidateTypes(migrationTypes);
        if (!IsValidId(packageId) || packageId == "application")
            throw new ArgumentException("Package ID must be 1–200 lowercase ASCII letters, digits, '-', '_', or '.', and cannot be application.", nameof(packageId));

        var types = migrationTypes.ToHashSet();
        foreach (var descriptor in services.Where(service => service.ServiceType == typeof(MigrationPackageRegistration)))
        {
            if (descriptor.ImplementationInstance is not MigrationPackageRegistration registration)
                throw new InvalidOperationException("Package migration registrations must be registered as instances.");

            if (registration.PackageId == packageId)
            {
                return types.SetEquals(registration.MigrationTypes)
                    ? services
                    : throw new InvalidOperationException($"Package '{packageId}' has conflicting migration registrations.");
            }

            if (registration.MigrationTypes.Any(types.Contains))
                throw new InvalidOperationException($"A migration is registered under both '{registration.PackageId}' and '{packageId}'.");
        }

        services.AddSingleton(new MigrationPackageRegistration(packageId, Array.AsReadOnly(types.ToArray())));
        return services;
    }

    public static IServiceCollection AddPackageMigrationSources(this IServiceCollection services, string packageId, params MigrationSource[] sources)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(sources);
        if (!IsValidId(packageId) || packageId == "application")
            throw new ArgumentException("Invalid package ID.", nameof(packageId));
        if (sources.Length == 0 || sources.Any(source => !IsValidSource(source)))
            throw new ArgumentException("Sources must have valid migration IDs and resource names.", nameof(sources));

        var unique = sources.Distinct().ToArray();
        if (unique.GroupBy(source => source.Version).Any(group => group.Count() > 1) ||
            unique.GroupBy(source => source.MigrationId).Any(group => group.Count() > 1) ||
            unique.GroupBy(source => (source.ResourceAssembly, source.ResourceName)).Any(group => group.Count() > 1))
            throw new InvalidOperationException($"Package '{packageId}' has conflicting migration sources.");

        foreach (var descriptor in services.Where(service => service.ServiceType == typeof(MigrationSourceRegistration)))
        {
            if (descriptor.ImplementationInstance is not MigrationSourceRegistration registration)
                throw new InvalidOperationException("Migration source registrations must be registered as instances.");
            if (registration.PackageId == packageId)
                return registration.Sources.ToHashSet().SetEquals(unique)
                    ? services
                    : throw new InvalidOperationException($"Package '{packageId}' has conflicting migration sources.");
        }

        services.AddSingleton(new MigrationSourceRegistration(packageId, Array.AsReadOnly(unique)));
        return services;
    }

    internal static bool IsValidId(string? id) =>
        id is { Length: > 0 and <= 200 } &&
        id.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_' or '.');

    private static bool IsValidSource(MigrationSource? source)
    {
        if (source is null || !IsValidId(source.MigrationId))
            return false;

        return source.ResourceAssembly is not null && !string.IsNullOrWhiteSpace(source.ResourceName);
    }

    private static void ValidateTypes(Type[]? migrationTypes)
    {
        ArgumentNullException.ThrowIfNull(migrationTypes);
        if (migrationTypes.Length == 0 || migrationTypes.Any(type => !IsValidMigrationType(type)))
            throw new ArgumentException("Package migrations must be public, non-abstract, closed migration types.", nameof(migrationTypes));
    }

    private static bool IsValidMigrationType(Type? type)
    {
        if (type is null || !typeof(Migration).IsAssignableFrom(type))
            return false;

        return type is
        {
            IsAbstract: false,
            ContainsGenericParameters: false,
            IsVisible: true
        };
    }
}

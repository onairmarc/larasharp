using System.Reflection;
using FluentMigrator;
using FluentMigrator.Infrastructure;
using FluentMigrator.Runner;
using FluentMigrator.Runner.Initialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Laravel.Database.Internal;

internal sealed class LaravelMigrationCatalog(IReadOnlyList<Type> types, IReadOnlyList<MigrationPackageRegistration> packages)
{
    public IReadOnlyList<Type> Types { get; } = Array.AsReadOnly(types.Where(type =>
        type.GetCustomAttribute<MigrationMaintenanceAttribute>() is null &&
        type.GetCustomAttribute<MigrationProfileAttribute>() is null).ToArray());

    public IReadOnlyList<Type> Declarations { get; } = types;

    public string Origin(Type type, MigrationVersionAttribute metadata)
    {
        var published = type.GetCustomAttributes().OfType<PublishedMigrationAttribute>().ToArray();
        if (published.Length > 1)
            throw Failure($"Migration {type.FullName} replaces more than one package migration.",
                new MigrationFailureContext(metadata.Version, null, metadata.MigrationId));

        if (published.Length == 1)
            return PackageOrigin(published[0].PackageMigration, metadata);

        var package = packages.SingleOrDefault(item => item.MigrationTypes.Contains(type));
        return package is null ? "application" : PackageOrigin(type, metadata, package);
    }

    private string PackageOrigin(Type packageType, MigrationVersionAttribute metadata, MigrationPackageRegistration? registration = null)
    {
        registration ??= packages.SingleOrDefault(item => item.MigrationTypes.Contains(packageType));
        var origin = registration?.PackageId ?? packageType.Assembly.GetName().Name?.ToLowerInvariant();
        if (!MigrationServiceCollectionExtensions.IsValidId(origin) || origin == "application")
            throw Failure($"Migration {packageType.FullName} has an invalid package ID.",
                new MigrationFailureContext(metadata.Version, null, metadata.MigrationId));

        return origin!;
    }

    private static InvalidOperationException Failure(string message, MigrationFailureContext context)
    {
        var error = new InvalidOperationException(message);
        MigrationFailureContext.Attach(error, context);
        return error;
    }
}

internal sealed class LaravelMigrationInformationLoader(
    LaravelMigrationCatalog catalog,
    IServiceProvider services,
    MigrationFailureTracker tracker,
    IOptions<RunnerOptions> options,
    IOptionsSnapshot<TypeFilterOptions> filters) : IMigrationInformationLoader
{
    private SortedList<long, IMigrationInfo>? _migrations;

    public SortedList<long, IMigrationInfo> LoadMigrations()
    {
        if (_migrations is not null)
            return _migrations;

        var migrations = new SortedList<long, IMigrationInfo>();
        foreach (var type in catalog.Types)
        {
            if (!MigrationNamespaceFilter.Matches(type, filters.Value))
                continue;

            var metadata = type.GetCustomAttribute<MigrationVersionAttribute>()
                           ?? throw new InvalidOperationException($"Migration {type.FullName} has no migration version.");

            if (!MigrationServiceCollectionExtensions.IsValidId(metadata.MigrationId))
                throw Failure($"Migration {type.FullName} has an invalid migration ID.", new MigrationFailureContext(metadata.Version, null, null));

            var origin = catalog.Origin(type, metadata);
            if (!MigrationTagFilter.Matches(type, options.Value.Tags ?? [], options.Value.IncludeUntaggedMigrations))
                continue;

            if (migrations.ContainsKey(metadata.Version))
            {
                var previous = catalog.Types.First(candidate =>
                    candidate != type && candidate.GetCustomAttribute<MigrationVersionAttribute>()?.Version == metadata.Version);
                var previousId = previous.GetCustomAttribute<MigrationVersionAttribute>()!.MigrationId;
                var previousOrigin = catalog.Origin(previous, previous.GetCustomAttribute<MigrationVersionAttribute>()!);
                throw Failure(
                    $"Duplicate migration version {metadata.Version}: {previousOrigin}/{previousId} and {origin}/{metadata.MigrationId}.",
                    new MigrationFailureContext(metadata.Version, origin, metadata.MigrationId));
            }

            var behavior = metadata.TransactionBehavior switch
            {
                MigrationTransactionBehavior.Default => TransactionBehavior.Default,
                MigrationTransactionBehavior.None => TransactionBehavior.None,
                _ => throw Failure($"Migration {type.FullName} has an invalid transaction behavior.",
                    new MigrationFailureContext(metadata.Version, origin, metadata.MigrationId))
            };
            var information = new MigrationInfo(metadata.Version, metadata.Description ?? type.Name, behavior, metadata.IsBreakingChange,
                () =>
                {
                    var context = new MigrationFailureContext(metadata.Version, origin, metadata.MigrationId);
                    tracker.Current = context;
                    return new LaravelMigrationAdapter((Migration)services.GetRequiredService(type), tracker, context);
                });

            foreach (var trait in type.GetCustomAttributes<MigrationTraitAttribute>(true))
                information.AddTrait(trait.Name, trait.Value);

            migrations.Add(metadata.Version, new LaravelNamedMigrationInfo(information, type));
        }

        _migrations = migrations;
        return migrations;
    }

    private static InvalidOperationException Failure(string message, MigrationFailureContext context)
    {
        var error = new InvalidOperationException(message);
        MigrationFailureContext.Attach(error, context);
        return error;
    }
}

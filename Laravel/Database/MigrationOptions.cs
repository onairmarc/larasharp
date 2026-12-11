using System.Reflection;

namespace Laravel.Database;

public sealed class MigrationOptions
{
    private bool _frozen;
    private readonly HashSet<Assembly> _assemblies = [];
    private readonly HashSet<Type> _types = [];

    internal IReadOnlyCollection<Assembly> Assemblies => _assemblies;

    internal IReadOnlyCollection<Type> Types => _types;

    internal IMigrationProvider? Provider { get; private set; }

    internal string? ConnectionString { get; private set; }

    internal string[]? Tags { get; private set; }

    internal bool IncludeUntaggedMigrations { get; private set; } = true;

    internal string? Profile { get; private set; }

    public void ScanAssemblyContaining<TMigration>() where TMigration : Migration
    {
        ThrowIfFrozen();
        _assemblies.Add(typeof(TMigration).Assembly);
    }

    internal void ScanAssembly(Assembly assembly)
    {
        ThrowIfFrozen();
        _assemblies.Add(assembly);
    }

    public void AddMigration<TMigration>() where TMigration : Migration
    {
        ThrowIfFrozen();
        if (typeof(TMigration).IsAbstract || typeof(TMigration).ContainsGenericParameters || !typeof(TMigration).IsVisible)
            throw new ArgumentException("Application migrations must be public, non-abstract, closed migration types.");

        _types.Add(typeof(TMigration));
    }

    public void UseProvider(IMigrationProvider provider, string connectionString)
    {
        ThrowIfFrozen();
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        if (Provider is not null)
            throw new InvalidOperationException("A migration provider has already been selected.");

        Provider = provider;
        ConnectionString = connectionString;
    }

    public void SelectTags(bool includeUntagged, params string[] tags)
    {
        ThrowIfFrozen();
        ArgumentNullException.ThrowIfNull(tags);
        if (tags.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Tags cannot be empty.", nameof(tags));

        Tags = tags.ToArray();
        IncludeUntaggedMigrations = includeUntagged;
    }

    public void SelectProfile(string profile)
    {
        ThrowIfFrozen();
        ArgumentException.ThrowIfNullOrWhiteSpace(profile);
        Profile = profile;
    }

    public void EnableAutomaticDiscovery()
    {
        throw new NotImplementedException("Automatic migration discovery is not implemented. Register migrations explicitly.");
    }

    internal void Freeze() => _frozen = true;

    private void ThrowIfFrozen()
    {
        if (_frozen)
            throw new InvalidOperationException("Migration options cannot be changed after configuration.");
    }
}

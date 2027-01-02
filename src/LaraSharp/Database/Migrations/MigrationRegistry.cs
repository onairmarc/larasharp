using System.Collections;
using System.Collections.ObjectModel;

namespace LaraSharp.Database.Migrations;

public sealed class MigrationRegistry : IReadOnlyCollection<MigrationRegistration>
{
    public MigrationRegistry(IEnumerable<MigrationRegistration> registrations) : this(ValidateBatch(registrations))
    {
    }

    private MigrationRegistry(Dictionary<string, MigrationRegistration> entries)
    {
        var sorted = entries.Values.ToList();
        sorted.Sort((left, right) => StringComparer.Ordinal.Compare(left.Name, right.Name));
        Registrations = sorted.AsReadOnly();
    }

    private static Dictionary<string, MigrationRegistration> ValidateBatch(
        IEnumerable<MigrationRegistration> registrations, Dictionary<string, MigrationRegistration>? existing = null)
    {
        ArgumentNullException.ThrowIfNull(registrations);

        var batch = new Dictionary<string, MigrationRegistration>(StringComparer.Ordinal);
        foreach (var registration in registrations)
        {
            if (registration is null)
            {
                throw new ArgumentException("Migration registrations cannot contain null entries.", nameof(registrations));
            }

            if (existing?.ContainsKey(registration.Name) == true || !batch.TryAdd(registration.Name, registration))
            {
                throw new ArgumentException($"Migration name '{registration.Name}' is registered more than once.", nameof(registrations));
            }
        }

        return batch;
    }

    internal sealed class Builder
    {
        private readonly Dictionary<string, MigrationRegistration> _entries = new(StringComparer.Ordinal);

        public void AddRange(IEnumerable<MigrationRegistration> registrations)
        {
            var batch = ValidateBatch(registrations, _entries);
            foreach (var entry in batch.Values)
            {
                _entries.Add(entry.Name, entry);
            }
        }

        public MigrationRegistry Build()
            => new(_entries);
    }

    public ReadOnlyCollection<MigrationRegistration> Registrations { get; }

    public int Count
        => Registrations.Count;

    public IEnumerator<MigrationRegistration> GetEnumerator()
        => Registrations.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator()
        => GetEnumerator();
}

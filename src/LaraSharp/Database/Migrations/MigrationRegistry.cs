using System.Collections;
using System.Collections.ObjectModel;

namespace LaraSharp.Database.Migrations;

public sealed class MigrationRegistry : IReadOnlyCollection<MigrationRegistration>
{
    public MigrationRegistry(IEnumerable<MigrationRegistration> registrations)
    {
        ArgumentNullException.ThrowIfNull(registrations);

        var entries = new List<MigrationRegistration>();
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var registration in registrations)
        {
            if (registration is null)
            {
                throw new ArgumentException("Migration registrations cannot contain null entries.", nameof(registrations));
            }

            if (!names.Add(registration.Name))
            {
                throw new ArgumentException($"Migration name '{registration.Name}' is registered more than once.", nameof(registrations));
            }

            entries.Add(registration);
        }

        entries.Sort((left, right) => StringComparer.Ordinal.Compare(left.Name, right.Name));
        Registrations = entries.AsReadOnly();
    }

    public ReadOnlyCollection<MigrationRegistration> Registrations { get; }

    public int Count
        => Registrations.Count;

    public IEnumerator<MigrationRegistration> GetEnumerator()
        => Registrations.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator()
        => GetEnumerator();
}
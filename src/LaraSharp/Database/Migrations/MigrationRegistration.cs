namespace LaraSharp.Database.Migrations;

public sealed class MigrationRegistration
{
    public MigrationRegistration(string name, Func<Migration> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(factory);

        Name = name;
        Factory = factory;
    }

    public string Name { get; }
    public Func<Migration> Factory { get; }

    public Migration CreateMigration()
        => Factory() ?? throw new InvalidOperationException($"Migration factory for '{Name}' returned null.");
}

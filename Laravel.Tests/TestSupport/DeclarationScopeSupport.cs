using Laravel.Database;

namespace Laravel.Tests.TestSupport;

public sealed class DeclarationScopeEvents
{
    public List<string> Events { get; } = [];
}

public sealed class DeclarationScope(DeclarationScopeEvents events) : IDisposable
{
    public Guid Id { get; } = Guid.NewGuid();

    public void Record(string name) => events.Events.Add($"{name}:{Id}");

    public void Dispose() => events.Events.Add($"disposed:{Id}");
}

[MigrationMaintenance(MigrationStage.BeforeProfiles)]
public sealed class ScopedOwnedMaintenance(DeclarationScope scope) : Migration
{
    public override void Up(MigrationOperations operations) => scope.Record("maintenance");

    public override void Down(MigrationOperations operations) { }
}

[MigrationProfile("scoped")]
public sealed class ScopedOwnedProfile(DeclarationScope scope) : Migration
{
    public override void Up(MigrationOperations operations) => scope.Record("profile");

    public override void Down(MigrationOperations operations) { }
}

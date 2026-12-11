using FluentMigrator.Runner;
using Laravel.Database;

namespace Laravel.Tests.TestSupport;

internal sealed class FailingConventionSet(Exception failure) : DefaultConventionSet, IAsyncDisposable
{
    public ValueTask DisposeAsync() => ValueTask.FromException(failure);
}

[MigrationProfile("activation-failure")]
public sealed class ActivationFailureProfile : Migration
{
    public ActivationFailureProfile(InvalidOperationException failure) => throw failure;

    public override void Up(MigrationOperations operations) { }

    public override void Down(MigrationOperations operations) { }
}

[MigrationMaintenance(MigrationStage.BeforeProfiles)]
public sealed class ActivationFailureMaintenance : Migration
{
    public ActivationFailureMaintenance(InvalidOperationException failure) => throw failure;

    public override void Up(MigrationOperations operations) { }

    public override void Down(MigrationOperations operations) { }
}

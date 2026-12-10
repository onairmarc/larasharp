using FluentMigrator.Runner.Constraints;
using Laravel.Database;

namespace Laravel.Tests.TestSupport;

internal static class ConstraintConcurrencySupport
{
    internal static readonly AsyncLocal<Action?> Callback = new();
}

internal sealed class CallbackConstraintAttribute()
    : MigrationConstraintAttribute(_ => Invoke())
{
    private static bool Invoke()
    {
        ConstraintConcurrencySupport.Callback.Value?.Invoke();
        return true;
    }
}

internal sealed class RejectCallbackConstraintAttribute()
    : MigrationConstraintAttribute(_ => Invoke())
{
    private static bool Invoke()
    {
        ConstraintConcurrencySupport.Callback.Value?.Invoke();
        return false;
    }
}

[MigrationVersion(20261210011, "callback-constraint")]
[CallbackConstraint]
internal sealed class CallbackConstraintMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("callback_constraint").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("callback_constraint");
}

[MigrationVersion(20261210012, "never-constraint")]
[CurrentVersionMigrationConstraint(long.MaxValue)]
internal sealed class NeverConstraintMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("never_constraint").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("never_constraint");
}

[MigrationVersion(20261210013, "rejected-callback-constraint")]
[RejectCallbackConstraint]
internal sealed class RejectedCallbackConstraintMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("rejected_callback").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("rejected_callback");
}

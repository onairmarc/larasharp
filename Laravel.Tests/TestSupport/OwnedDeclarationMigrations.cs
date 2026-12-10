using Laravel.Database;

namespace Laravel.Tests.TestSupport;

internal sealed class ThrowingOwnedConstraintAttribute()
    : FluentMigrator.Runner.Constraints.MigrationConstraintAttribute(_ => throw new InvalidOperationException("constraint failed"));

[MigrationVersion(20261210009, "constraint-failure")]
[ThrowingOwnedConstraint]
internal sealed class ConstraintFailureMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("constraint_failure").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("constraint_failure");
}

[MigrationVersion(20261210008, "constrained-owned")]
[FluentMigrator.Runner.Constraints.CurrentVersionMigrationConstraint(20261210001)]
internal sealed class ConstrainedOwnedMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("constrained_owned").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("constrained_owned");
}

[MigrationVersion(20261210005, "automatic-owned-script")]
internal sealed class AutomaticOwnedScript : AutoScriptMigration;

[MigrationVersion(20261210006, "missing-owned-script")]
internal sealed class MissingOwnedScript : AutoScriptMigration;

[MigrationMaintenance(MigrationStage.BeforeAll)]
internal sealed class BeforeAllOwnedMaintenance : Migration
{
    public override void Up(MigrationOperations operations) => operations.Execute.Sql("CREATE TABLE declaration_events (name TEXT)");

    public override void Down(MigrationOperations operations) { }
}

[MigrationMaintenance(MigrationStage.BeforeProfiles)]
internal sealed class BeforeProfilesOwnedMaintenance : Migration
{
    public override void Up(MigrationOperations operations) => operations.Execute.Sql("INSERT INTO declaration_events VALUES ('maintenance')");

    public override void Down(MigrationOperations operations) { }
}

[MigrationMaintenance(MigrationStage.BeforeProfiles)]
internal sealed class AlphaOrderedMaintenance : Migration
{
    public override void Up(MigrationOperations operations) => operations.Execute.Sql("INSERT INTO declaration_events VALUES ('alpha')");

    public override void Down(MigrationOperations operations) { }
}

[MigrationMaintenance(MigrationStage.BeforeProfiles)]
internal sealed class ZebraOrderedMaintenance : Migration
{
    public override void Up(MigrationOperations operations) => operations.Execute.Sql("INSERT INTO declaration_events VALUES ('zebra')");

    public override void Down(MigrationOperations operations) { }
}

[MigrationMaintenance(MigrationStage.BeforeProfiles)]
internal sealed class TransactionalFailingMaintenance : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.Execute.Sql("CREATE TABLE maintenance_partial (id INTEGER)");
        operations.Execute.Sql("INSERT INTO missing_maintenance_table VALUES (1)");
    }

    public override void Down(MigrationOperations operations) { }
}

[MigrationMaintenance(MigrationStage.BeforeProfiles, TransactionBehavior = MigrationTransactionBehavior.None)]
internal sealed class NontransactionalFailingMaintenance : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.Execute.Sql("CREATE TABLE maintenance_partial (id INTEGER)");
        operations.Execute.Sql("INSERT INTO missing_maintenance_table VALUES (1)");
    }

    public override void Down(MigrationOperations operations) { }
}

[MigrationMaintenance(MigrationStage.BeforeProfiles)]
[MigrationTags(MigrationTagBehavior.RequireAny, "blue")]
internal sealed class TaggedOwnedMaintenance : Migration
{
    public override void Up(MigrationOperations operations) => operations.Execute.Sql("CREATE TABLE tagged_maintenance (id INTEGER)");

    public override void Down(MigrationOperations operations) { }
}

[MigrationProfile("demo")]
internal sealed class DemoOwnedProfile : Migration
{
    public override void Up(MigrationOperations operations) => operations.Execute.Sql("INSERT INTO declaration_events VALUES ('profile')");

    public override void Down(MigrationOperations operations) { }
}

[MigrationProfile("other")]
internal sealed class OtherOwnedProfile : Migration
{
    public override void Up(MigrationOperations operations) => operations.Execute.Sql("INSERT INTO declaration_events VALUES ('other')");

    public override void Down(MigrationOperations operations) { }
}

[MigrationProfile("failure")]
internal sealed class FailingOwnedProfile : Migration
{
    public override void Up(MigrationOperations operations) => operations.Execute.Sql("INSERT INTO missing_profile_table VALUES (1)");

    public override void Down(MigrationOperations operations) { }
}

[MigrationVersion(20261210004, "tagged-owned")]
[MigrationTags(MigrationTagBehavior.RequireAny, "blue", "green")]
[FluentMigrator.Tags(FluentMigrator.TagBehavior.RequireAny, "blue", "green")]
internal sealed class TaggedOwnedMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("tagged_owned").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("tagged_owned");
}

[MigrationVersion(20261210007, "all-tagged-owned")]
[MigrationTags(MigrationTagBehavior.RequireAll, "blue", "green")]
[FluentMigrator.Tags(FluentMigrator.TagBehavior.RequireAll, "blue", "green")]
internal sealed class AllTaggedOwnedMigration : Migration
{
    public override void Up(MigrationOperations operations) { }

    public override void Down(MigrationOperations operations) { }
}

[TimestampedMigration(2026, 12, 10, 8, 9, 7, "timestamped-owned")]
[MigrationTrait("category", "example")]
internal sealed class TimestampedOwnedMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("timestamped_owned").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("timestamped_owned");
}

[MigrationVersion(20261210001, "automatic-reversal")]
internal sealed class AutomaticReversalMigration : AutoReversingMigration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("automatic_reversal").Int64("id");
}

[MigrationVersion(20261210002, "irreversible-reversal")]
internal sealed class IrreversibleReversalMigration : AutoReversingMigration
{
    public override void Up(MigrationOperations operations) => operations.Execute.Sql("CREATE TABLE irreversible_reversal (id INTEGER)");
}

[MigrationVersion(20261210003, "forward-only")]
internal sealed class ForwardOnlyOwnedMigration : ForwardOnlyMigration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("forward_only_owned").Int64("id");
}

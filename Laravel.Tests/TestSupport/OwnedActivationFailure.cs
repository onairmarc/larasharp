using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261208006, "activation-failure")]
internal sealed class OwnedActivationFailure : Migration
{
    public OwnedActivationFailure(InvalidOperationException error) => throw error;

    public override void Up(MigrationOperations operations) => operations.CreateTable("activation_failure").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("activation_failure");
}

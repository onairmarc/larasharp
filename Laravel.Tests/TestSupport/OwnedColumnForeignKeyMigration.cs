using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261209032, "create-column-foreign-key")]
public sealed class OwnedColumnForeignKeyMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Create.Column("owner_id").OnTable("dependent").AsInt64()
            .ForeignKey("owners", "id").OnDelete(System.Data.Rule.Cascade).OnUpdate(System.Data.Rule.Cascade);

    public override void Down(MigrationOperations operations) =>
        operations.Delete.Column("owner_id").FromTable("dependent");
}

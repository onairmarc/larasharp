using Laravel.Database;

namespace Laravel.Tests.TestSupport;

public sealed class MissingOwnedVersion : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("invalid_owned").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("invalid_owned");
}

[MigrationVersion(20261208001)]
public sealed class DuplicateOwnedVersion : Migration
{
    public override void Up(MigrationOperations operations) => operations.CreateTable("invalid_owned").Int64("id");

    public override void Down(MigrationOperations operations) => operations.DropTable("invalid_owned");
}



using Laravel.Database;

namespace Laravel.Tests.TestSupport;

public sealed class ProviderInspectionResults
{
    public bool SchemaExists { get; set; }
    public bool SequenceExists { get; set; }
    public bool NamedSequenceExists { get; set; }
}

[MigrationVersion(20261209104, "provider-inspection")]
public sealed class OwnedProviderInspectionMigration(ProviderInspectionResults results) : Migration
{
    public override void Up(MigrationOperations operations)
    {
        results.SchemaExists = operations.Schema.Schema("owned_schema").Exists();
        results.SequenceExists = operations.Schema.Sequence("owned_sequence").Exists();
        results.NamedSequenceExists = operations.Schema.Schema("owned_schema").Sequence("owned_sequence").Exists();
    }

    public override void Down(MigrationOperations operations) { }
}

[MigrationVersion(20261209105, "provider-inspection-failure")]
public sealed class OwnedProviderInspectionFailureMigration : Migration
{
    public override void Up(MigrationOperations operations) =>
        operations.Schema.Schema("missing_schema").Table("missing_table").Exists();

    public override void Down(MigrationOperations operations) { }
}

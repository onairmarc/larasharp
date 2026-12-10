using Laravel.Database;

namespace Laravel.Tests.TestSupport;

public sealed class SchemaInspectionResults
{
    public bool ExistingTable { get; set; }
    public bool ExistingColumn { get; set; }
    public bool MissingColumn { get; set; }
    public bool ExistingIndex { get; set; }
    public bool QueuedTable { get; set; }
}

[MigrationVersion(20261209004, "inspect-owned-schema")]
public sealed class OwnedSchemaInspectionMigration(SchemaInspectionResults results) : Migration
{
    public override void Up(MigrationOperations operations)
    {
        results.ExistingTable = operations.Schema.Table("inspection_source").Exists();
        results.ExistingColumn = operations.Schema.Table("inspection_source").Column("id").Exists();
        results.MissingColumn = operations.Schema.Table("inspection_source").Column("missing").Exists();
        results.ExistingIndex = operations.Schema.Table("inspection_source").Index("inspection_index").Exists();
        operations.CreateTable("inspection_queued").Int64("id");
        results.QueuedTable = operations.Schema.Table("inspection_queued").Exists();
    }

    public override void Down(MigrationOperations operations) => operations.DropTable("inspection_queued");
}

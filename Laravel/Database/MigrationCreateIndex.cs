namespace Laravel.Database;

public interface MigrationCreateIndexForTable
{
    MigrationCreateIndexOnColumnOrInSchema OnTable(string tableName);
}

public interface MigrationCreateIndexOnColumnOrInSchema : MigrationCreateIndexOnColumn
{
    MigrationCreateIndexOnColumn InSchema(string schemaName);
}

public interface MigrationCreateIndexOnColumn
{
    MigrationCreateIndexColumnOptions OnColumn(string columnName);

    MigrationCreateIndexOptions WithOptions();
}

public interface MigrationCreateIndexColumnOptions
{
    MigrationCreateIndexMoreColumnOptions Ascending();

    MigrationCreateIndexMoreColumnOptions Descending();

    MigrationCreateIndexColumnUniqueOptions Unique();
}

public interface MigrationCreateIndexMoreColumnOptions : MigrationCreateIndexOnColumn
{
    MigrationIndexColumn CurrentColumn { get; }
}

public interface MigrationCreateIndexColumnUniqueOptions : MigrationCreateIndexOnColumn
{
    MigrationIndexColumn CurrentColumn { get; }
}

public interface MigrationCreateIndexOptions
{
    MigrationCreateIndexOnColumn Unique();

    MigrationCreateIndexOnColumn NonClustered();

    MigrationCreateIndexOnColumn Clustered();
}

public enum MigrationIndexDirection
{
    Ascending,
    Descending
}

public interface MigrationIndexColumn
{
    string Name { get; set; }

    MigrationIndexDirection Direction { get; set; }

    IDictionary<string, object> AdditionalFeatures { get; }
}

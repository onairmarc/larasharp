using FluentMigrator.Builders.Create.Index;
using FluentMigrator.Model;

namespace Laravel.Database.Internal;

internal sealed class CreateIndexForTable(ICreateIndexForTableSyntax builder) : MigrationCreateIndexForTable
{
    public MigrationCreateIndexOnColumnOrInSchema OnTable(string tableName)
        => new CreateIndexOnColumnOrInSchema(builder.OnTable(tableName));
}

internal class CreateIndexOnColumn(ICreateIndexOnColumnSyntax builder) : MigrationCreateIndexOnColumn
{
    public MigrationCreateIndexColumnOptions OnColumn(string columnName)
        => new CreateIndexColumnOptions(builder.OnColumn(columnName));

    public MigrationCreateIndexOptions WithOptions()
        => new CreateIndexOptions(builder.WithOptions());
}

internal sealed class CreateIndexOnColumnOrInSchema(ICreateIndexOnColumnOrInSchemaSyntax builder)
    : CreateIndexOnColumn(builder), MigrationCreateIndexOnColumnOrInSchema
{
    public MigrationCreateIndexOnColumn InSchema(string schemaName)
        => new CreateIndexOnColumn(builder.InSchema(schemaName));
}

internal sealed class CreateIndexColumnOptions(ICreateIndexColumnOptionsSyntax builder) : MigrationCreateIndexColumnOptions
{
    public MigrationCreateIndexMoreColumnOptions Ascending()
        => new CreateIndexMoreColumnOptions(builder.Ascending());

    public MigrationCreateIndexMoreColumnOptions Descending()
        => new CreateIndexMoreColumnOptions(builder.Descending());

    public MigrationCreateIndexColumnUniqueOptions Unique()
        => new CreateIndexColumnUniqueOptions(builder.Unique());
}

internal sealed class CreateIndexMoreColumnOptions(ICreateIndexMoreColumnOptionsSyntax builder)
    : CreateIndexOnColumn(builder), MigrationCreateIndexMoreColumnOptions
{
    public MigrationIndexColumn CurrentColumn => new IndexColumn(builder.CurrentColumn);
}

internal sealed class CreateIndexColumnUniqueOptions(ICreateIndexColumnUniqueOptionsSyntax builder)
    : CreateIndexOnColumn(builder), MigrationCreateIndexColumnUniqueOptions
{
    public MigrationIndexColumn CurrentColumn => new IndexColumn(builder.CurrentColumn);
}

internal sealed class CreateIndexOptions(ICreateIndexOptionsSyntax builder) : MigrationCreateIndexOptions
{
    public MigrationCreateIndexOnColumn Unique()
        => new CreateIndexOnColumn(builder.Unique());

    public MigrationCreateIndexOnColumn NonClustered()
        => new CreateIndexOnColumn(builder.NonClustered());

    public MigrationCreateIndexOnColumn Clustered()
        => new CreateIndexOnColumn(builder.Clustered());
}

internal sealed class IndexColumn(IndexColumnDefinition column) : MigrationIndexColumn
{
    public string Name
    {
        get => column.Name;
        set => column.Name = value;
    }

    public MigrationIndexDirection Direction
    {
        get => (MigrationIndexDirection)column.Direction;
        set => column.Direction = (Direction)value;
    }

    public IDictionary<string, object> AdditionalFeatures => column.AdditionalFeatures;
}

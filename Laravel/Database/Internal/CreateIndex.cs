using FluentMigrator.Model;

namespace Laravel.Database.Internal;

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

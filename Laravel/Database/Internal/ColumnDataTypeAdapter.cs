using System.Data;
using FluentMigrator.Model;

namespace Laravel.Database.Internal;

internal sealed class ColumnDataTypeAdapter(MigrationColumnDataType source) : IColumnDataType
{
    public DbType? Type { get => source.Type; set => source.Type = value; }

    public int? Size { get => source.Size; set => source.Size = value; }

    public int? Precision { get => source.Precision; set => source.Precision = value; }

    public string? CollationName { get => source.CollationName; set => source.CollationName = value; }

    public string? CustomType { get => source.CustomType; set => source.CustomType = value; }

    public string? Expression { get => source.Expression; set => source.Expression = value; }

    public bool ExpressionStored { get => source.ExpressionStored; set => source.ExpressionStored = value; }
}

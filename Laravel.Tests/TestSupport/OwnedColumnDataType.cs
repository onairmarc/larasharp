using System.Data;
using Laravel.Database;

namespace Laravel.Tests.TestSupport;

public sealed class OwnedColumnDataType : MigrationColumnDataType
{
    public DbType? Type { get; set; }

    public int? Size { get; set; }

    public int? Precision { get; set; }

    public string? CollationName { get; set; }

    public string? CustomType { get; set; }

    public string? Expression { get; set; }

    public bool ExpressionStored { get; set; }
}

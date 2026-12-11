namespace Laravel.Database;

public interface MigrationColumnDataType
{
    System.Data.DbType? Type { get; set; }

    int? Size { get; set; }

    int? Precision { get; set; }

    string? CollationName { get; set; }

    string? CustomType { get; set; }

    string? Expression { get; set; }

    bool ExpressionStored { get; set; }
}

public enum MigrationSystemMethod
{
    NewGuid,
    NewSequentialId,
    CurrentDateTime,
    CurrentDateTimeOffset,
    CurrentUTCDateTime,
    CurrentUser
}

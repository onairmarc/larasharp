namespace Laravel.Database;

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

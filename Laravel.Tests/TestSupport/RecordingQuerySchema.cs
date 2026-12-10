using FluentMigrator;

namespace Laravel.Tests.TestSupport;

internal sealed class RecordingQuerySchema : IQuerySchema
{
    public string DatabaseType => "recording";
    public IList<string> DatabaseTypeAliases => [];
    public List<(string? Schema, string Sequence)> Sequences { get; } = [];
    public List<string> Schemas { get; } = [];

    public bool SchemaExists(string schemaName)
    {
        Schemas.Add(schemaName);
        return true;
    }

    public bool SequenceExists(string? schemaName, string sequenceName)
    {
        Sequences.Add((schemaName, sequenceName));
        return schemaName is not null;
    }

    public bool TableExists(string? schemaName, string tableName) => throw new NotSupportedException();
    public bool ColumnExists(string? schemaName, string tableName, string columnName) => throw new NotSupportedException();
    public bool ConstraintExists(string? schemaName, string tableName, string constraintName) => throw new NotSupportedException();
    public bool IndexExists(string? schemaName, string tableName, string indexName) => throw new NotSupportedException();
    public bool DefaultValueExists(string? schemaName, string tableName, string columnName, object defaultValue) => throw new NotSupportedException();
}

using FluentMigrator.Builders.Schema;
using FluentMigrator.Builders.Schema.Schema;
using FluentMigrator.Builders.Schema.Table;

namespace Laravel.Database.Internal;

internal sealed class SchemaOperations(ISchemaExpressionRoot root) : MigrationSchema
{
    public MigrationSchemaTable Table(string tableName) => new SchemaTable(root.Table(tableName));

    public MigrationNamedSchema Schema(string schemaName) => new NamedSchema(root.Schema(schemaName));

    public MigrationSchemaSequence Sequence(string sequenceName) => new SchemaExistence(root.Sequence(sequenceName).Exists);

    private sealed class NamedSchema(ISchemaSchemaSyntax query) : MigrationNamedSchema
    {
        public bool Exists() => query.Exists();

        public MigrationSchemaTable Table(string tableName) => new SchemaTable(query.Table(tableName));

        public MigrationSchemaSequence Sequence(string sequenceName) => new SchemaExistence(query.Sequence(sequenceName).Exists);
    }

    private sealed class SchemaTable(ISchemaTableSyntax query) : MigrationSchemaTable
    {
        public bool Exists() => query.Exists();

        public MigrationSchemaColumn Column(string columnName) => new SchemaExistence(query.Column(columnName).Exists);

        public MigrationSchemaIndex Index(string indexName) => new SchemaExistence(query.Index(indexName).Exists);

        public MigrationSchemaConstraint Constraint(string constraintName) => new SchemaExistence(query.Constraint(constraintName).Exists);
    }

    private sealed class SchemaExistence(Func<bool> exists) :
        MigrationSchemaColumn, MigrationSchemaIndex, MigrationSchemaConstraint, MigrationSchemaSequence
    {
        public bool Exists() => exists();
    }
}

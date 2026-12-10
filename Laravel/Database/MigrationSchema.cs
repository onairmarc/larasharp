namespace Laravel.Database;

public interface MigrationSchema
{
    MigrationSchemaTable Table(string tableName);

    MigrationNamedSchema Schema(string schemaName);

    MigrationSchemaSequence Sequence(string sequenceName);
}

public interface MigrationNamedSchema
{
    bool Exists();

    MigrationSchemaTable Table(string tableName);

    MigrationSchemaSequence Sequence(string sequenceName);
}

public interface MigrationSchemaTable
{
    bool Exists();

    MigrationSchemaColumn Column(string columnName);

    MigrationSchemaIndex Index(string indexName);

    MigrationSchemaConstraint Constraint(string constraintName);
}

public interface MigrationSchemaColumn
{
    bool Exists();
}

public interface MigrationSchemaIndex
{
    bool Exists();
}

public interface MigrationSchemaConstraint
{
    bool Exists();
}

public interface MigrationSchemaSequence
{
    bool Exists();
}

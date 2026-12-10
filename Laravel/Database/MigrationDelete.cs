namespace Laravel.Database;

public interface MigrationDelete
{
    MigrationDeleteDataOrSchema FromTable(string tableName);

    void Schema(string schemaName);

    MigrationDeleteTable Table(string tableName);

    MigrationDeleteColumn Column(string columnName);

    MigrationDeleteIndex Index();

    MigrationDeleteIndex Index(string indexName);

    MigrationDeleteConstraint PrimaryKey(string primaryKeyName);

    MigrationDeleteConstraint UniqueConstraint();

    MigrationDeleteConstraint UniqueConstraint(string constraintName);

    MigrationDeleteDefaultConstraint DefaultConstraint();

    MigrationDeleteForeignKey ForeignKey();

    MigrationDeleteNamedForeignKey ForeignKey(string foreignKeyName);

    MigrationDeleteInSchema Sequence(string sequenceName);
}

public interface MigrationDeleteInSchema
{
    void InSchema(string schemaName);
}

public interface MigrationDeleteTable : MigrationDeleteInSchema
{
    MigrationDeleteInSchema IfExists();
}

public interface MigrationDeleteColumn
{
    MigrationDeleteColumn Column(string columnName);

    MigrationDeleteInSchema FromTable(string tableName);
}

public interface MigrationDeleteIndex
{
    MigrationDeleteIndexColumnsOrSchema OnTable(string tableName);

    MigrationDeleteIndexOptions WithOptions();
}

public interface MigrationDeleteIndexColumnsOrSchema : MigrationDeleteIndexColumns
{
    MigrationDeleteIndexColumns InSchema(string schemaName);
}

public interface MigrationDeleteIndexColumns
{
    MigrationDeleteIndexOptions OnColumn(string columnName);

    MigrationDeleteIndexOptions OnColumns(params string[] columnNames);

    MigrationDeleteIndexOptions WithOptions();
}

public interface MigrationDeleteIndexOptions;

public interface MigrationDeleteConstraint
{
    MigrationDeleteConstraintOptions FromTable(string tableName);
}

public interface MigrationDeleteConstraintOptions : MigrationDeleteConstraintColumns
{
    MigrationDeleteConstraintOptions InSchema(string schemaName);
}

public interface MigrationDeleteConstraintColumns
{
    void Column(string columnName);

    void Columns(params string[] columnNames);
}

public interface MigrationDeleteDefaultConstraint
{
    MigrationDeleteDefaultColumnOrSchema OnTable(string tableName);
}

public interface MigrationDeleteDefaultColumnOrSchema : MigrationDeleteDefaultColumn
{
    MigrationDeleteDefaultColumn InSchema(string schemaName);
}

public interface MigrationDeleteDefaultColumn
{
    void OnColumn(string columnName);
}

public interface MigrationDeleteNamedForeignKey
{
    MigrationDeleteInSchema OnTable(string foreignTableName);
}

public interface MigrationDeleteForeignKey
{
    MigrationDeleteForeignColumnsOrSchema FromTable(string foreignTableName);
}

public interface MigrationDeleteForeignColumnsOrSchema : MigrationDeleteForeignColumns
{
    MigrationDeleteForeignColumns InSchema(string foreignSchemaName);
}

public interface MigrationDeleteForeignColumns
{
    MigrationDeleteForeignKeyToTable ForeignColumn(string column);

    MigrationDeleteForeignKeyToTable ForeignColumns(params string[] columns);
}

public interface MigrationDeleteForeignKeyToTable
{
    MigrationDeletePrimaryColumns ToTable(string table);
}

public interface MigrationDeletePrimaryColumns
{
    void PrimaryColumn(string column);

    void PrimaryColumns(params string[] columns);
}

namespace Laravel.Database;

public interface MigrationCreate
{
    MigrationCreateSchemaOptions Schema(string schemaName);

    MigrationCreateTableStart Table(string tableName);

    MigrationCreateColumnOnTable Column(string columnName);

    MigrationCreateForeignKey ForeignKey();

    MigrationCreateForeignKey ForeignKey(string foreignKeyName);

    MigrationCreateIndexForTable Index();

    MigrationCreateIndexForTable Index(string indexName);

    MigrationCreateConstraint PrimaryKey();

    MigrationCreateConstraint PrimaryKey(string primaryKeyName);

    MigrationCreateConstraint UniqueConstraint();

    MigrationCreateConstraint UniqueConstraint(string constraintName);

    MigrationCreateSequenceInSchema Sequence(string sequenceName);
}

public interface MigrationCreateForeignKey
{
    MigrationCreateForeignColumnsOrSchema FromTable(string table);
}

public interface MigrationCreateForeignColumnsOrSchema : MigrationCreateForeignColumns
{
    MigrationCreateForeignColumns InSchema(string schemaName);
}

public interface MigrationCreateForeignColumns
{
    MigrationCreateForeignKeyToTable ForeignColumn(string column);

    MigrationCreateForeignKeyToTable ForeignColumns(params string[] columns);
}

public interface MigrationCreateForeignKeyToTable
{
    MigrationCreatePrimaryColumnsOrSchema ToTable(string table);
}

public interface MigrationCreatePrimaryColumnsOrSchema : MigrationCreatePrimaryColumns
{
    MigrationCreatePrimaryColumns InSchema(string schemaName);
}

public interface MigrationCreatePrimaryColumns
{
    MigrationCreateForeignKeyCascade PrimaryColumn(string column);

    MigrationCreateForeignKeyCascade PrimaryColumns(params string[] columns);
}

public interface MigrationCreateForeignKeyCascade
{
    MigrationCreateForeignKeyCascade OnDelete(System.Data.Rule rule);

    MigrationCreateForeignKeyCascade OnUpdate(System.Data.Rule rule);

    void OnDeleteOrUpdate(System.Data.Rule rule);
}

public interface MigrationCreateSchemaOptions;

public interface MigrationCreateConstraint
{
    MigrationCreateConstraintColumnsOrSchema OnTable(string tableName);
}

public interface MigrationCreateConstraintColumnsOrSchema : MigrationCreateConstraintColumns, MigrationCreateConstraintSchema;

public interface MigrationCreateConstraintSchema
{
    MigrationCreateConstraintColumns WithSchema(string schemaName);
}

public interface MigrationCreateConstraintColumns
{
    MigrationCreateConstraintOptions Column(string columnName);

    MigrationCreateConstraintOptions Columns(params string[] columnNames);
}

public interface MigrationCreateConstraintOptions;

public interface MigrationCreateSequenceInSchema : MigrationCreateSequence
{
    MigrationCreateSequence InSchema(string schemaName);
}

public interface MigrationCreateSequence
{
    MigrationCreateSequence IncrementBy(long increment);

    MigrationCreateSequence MinValue(long minValue);

    MigrationCreateSequence MaxValue(long maxValue);

    MigrationCreateSequence StartWith(long startWith);

    MigrationCreateSequence Cache(long value);

    MigrationCreateSequence Cycle();
}

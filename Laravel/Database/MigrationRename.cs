namespace Laravel.Database;

public interface MigrationRename
{
    RenameTableToOrInSchema Table(string oldName);

    RenameColumnTable Column(string oldName);
}

public interface RenameTableToOrInSchema : RenameTableTo
{
    RenameTableTo InSchema(string schemaName);
}

public interface RenameTableTo
{
    RenameInSchema To(string name);
}

public interface RenameInSchema
{
    void InSchema(string schemaName);
}

public interface RenameColumnTable
{
    RenameColumnToOrInSchema OnTable(string tableName);
}

public interface RenameColumnToOrInSchema : RenameColumnTo
{
    RenameColumnTo InSchema(string schemaName);
}

public interface RenameColumnTo
{
    void To(string name);
}

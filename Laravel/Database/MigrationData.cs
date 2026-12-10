namespace Laravel.Database;

public interface MigrationInsert
{
    MigrationInsertDataOrSchema IntoTable(string tableName);
}

public interface MigrationInsertDataOrSchema : MigrationInsertData
{
    MigrationInsertData InSchema(string schemaName);
}

public interface MigrationInsertData
{
    MigrationInsertData Row(object record);

    MigrationInsertData Rows(params object[] records);

    MigrationInsertData Row(IDictionary<string, object> record);

    MigrationInsertData Rows(params IDictionary<string, object>[] records);
}

public interface MigrationUpdate
{
    MigrationUpdateSetOrSchema Table(string tableName);
}

public interface MigrationUpdateSetOrSchema : MigrationUpdateSet
{
    MigrationUpdateSet InSchema(string schemaName);
}

public interface MigrationUpdateSet
{
    MigrationUpdateWhere Set(object data);

    MigrationUpdateWhere Set(IDictionary<string, object> data);
}

public interface MigrationUpdateWhere
{
    void Where(object data);

    void Where(IDictionary<string, object> data);

    void AllRows();
}

public interface MigrationDeleteDataOrSchema : MigrationDeleteData
{
    MigrationDeleteData InSchema(string schemaName);
}

public interface MigrationDeleteData
{
    MigrationDeleteData Row(object data);

    void AllRows();

    void IsNull(string columnName);
}

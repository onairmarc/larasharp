using FluentMigrator.Builders.Delete;
using FluentMigrator.Builders.Insert;
using FluentMigrator.Builders.Update;

namespace Laravel.Database.Internal;

internal sealed class InsertOperations(IInsertExpressionRoot root) : MigrationInsert
{
    public MigrationInsertDataOrSchema IntoTable(string tableName) => new InsertDataOrSchema(root.IntoTable(tableName));
}

internal class InsertData(IInsertDataSyntax builder) : MigrationInsertData
{
    public MigrationInsertData Row(object record) => new InsertData(builder.Row(record));

    public MigrationInsertData Rows(params object[] records) => new InsertData(builder.Rows(records));

    public MigrationInsertData Row(IDictionary<string, object> record) => new InsertData(builder.Row(record));

    public MigrationInsertData Rows(params IDictionary<string, object>[] records) => new InsertData(builder.Rows(records));
}

internal sealed class InsertDataOrSchema(IInsertDataOrInSchemaSyntax builder) : InsertData(builder), MigrationInsertDataOrSchema
{
    public MigrationInsertData InSchema(string schemaName) => new InsertData(builder.InSchema(schemaName));
}

internal sealed class UpdateOperations(IUpdateExpressionRoot root) : MigrationUpdate
{
    public MigrationUpdateSetOrSchema Table(string tableName) => new UpdateSetOrSchema(root.Table(tableName));
}

internal class UpdateSet(IUpdateSetSyntax builder) : MigrationUpdateSet
{
    public MigrationUpdateWhere Set(object data) => new UpdateWhere(builder.Set(data));

    public MigrationUpdateWhere Set(IDictionary<string, object> data) => new UpdateWhere(builder.Set(data));
}

internal sealed class UpdateSetOrSchema(IUpdateSetOrInSchemaSyntax builder) : UpdateSet(builder), MigrationUpdateSetOrSchema
{
    public MigrationUpdateSet InSchema(string schemaName) => new UpdateSet(builder.InSchema(schemaName));
}

internal sealed class UpdateWhere(IUpdateWhereSyntax builder) : MigrationUpdateWhere
{
    public void Where(object data) => builder.Where(data);

    public void Where(IDictionary<string, object> data) => builder.Where(data);

    public void AllRows() => builder.AllRows();
}

internal class DeleteData(IDeleteDataSyntax builder) : MigrationDeleteData
{
    public MigrationDeleteData Row(object data) => new DeleteData(builder.Row(data));

    public void AllRows() => builder.AllRows();

    public void IsNull(string columnName) => builder.IsNull(columnName);
}

internal sealed class DeleteDataOrSchema(IDeleteDataOrInSchemaSyntax builder) : DeleteData(builder), MigrationDeleteDataOrSchema
{
    public MigrationDeleteData InSchema(string schemaName) => new DeleteData(builder.InSchema(schemaName));
}

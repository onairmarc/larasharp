using FluentMigrator.Builders;
using FluentMigrator.Builders.Delete;
using FluentMigrator.Builders.Delete.Column;
using FluentMigrator.Builders.Delete.Index;
using FluentMigrator.Builders.Delete.Constraint;
using FluentMigrator.Builders.Delete.DefaultConstraint;
using FluentMigrator.Builders.Delete.ForeignKey;

namespace Laravel.Database.Internal;

internal sealed class DeleteOperations(IDeleteExpressionRoot root) : MigrationDelete
{
    public MigrationDeleteDataOrSchema FromTable(string tableName) => new DeleteDataOrSchema(root.FromTable(tableName));

    public void Schema(string schemaName) => root.Schema(schemaName);

    public MigrationDeleteTable Table(string tableName) => new DeleteTable(root.Table(tableName));

    public MigrationDeleteColumn Column(string columnName) => new DeleteColumn(root.Column(columnName));

    public MigrationDeleteIndex Index() => new DeleteIndex(root.Index());

    public MigrationDeleteIndex Index(string indexName) => new DeleteIndex(root.Index(indexName));

    public MigrationDeleteConstraint PrimaryKey(string primaryKeyName) => new DeleteConstraint(root.PrimaryKey(primaryKeyName));

    public MigrationDeleteConstraint UniqueConstraint() => new DeleteConstraint(root.UniqueConstraint());

    public MigrationDeleteConstraint UniqueConstraint(string constraintName) => new DeleteConstraint(root.UniqueConstraint(constraintName));

    public MigrationDeleteDefaultConstraint DefaultConstraint() => new DeleteDefaultConstraint(root.DefaultConstraint());

    public MigrationDeleteForeignKey ForeignKey() => new DeleteForeignKey(root.ForeignKey());

    public MigrationDeleteNamedForeignKey ForeignKey(string foreignKeyName) => new DeleteNamedForeignKey(root.ForeignKey(foreignKeyName));

    public MigrationDeleteInSchema Sequence(string sequenceName) => new DeleteInSchema(root.Sequence(sequenceName));

    private sealed class DeleteTable(IIfExistsOrInSchemaSyntax builder) : MigrationDeleteTable
    {
        public void InSchema(string schemaName) => builder.InSchema(schemaName);

        public MigrationDeleteInSchema IfExists() => new DeleteInSchema(builder.IfExists());
    }

    private sealed class DeleteInSchema(IInSchemaSyntax builder) : MigrationDeleteInSchema
    {
        public void InSchema(string schemaName) => builder.InSchema(schemaName);
    }

    private sealed class DeleteColumn(IDeleteColumnFromTableSyntax builder) : MigrationDeleteColumn
    {
        public MigrationDeleteColumn Column(string columnName) => new DeleteColumn(builder.Column(columnName));

        public MigrationDeleteInSchema FromTable(string tableName) => new DeleteInSchema(builder.FromTable(tableName));
    }

    private sealed class DeleteIndex(IDeleteIndexForTableSyntax builder) : MigrationDeleteIndex
    {
        public MigrationDeleteIndexColumnsOrSchema OnTable(string tableName) => new DeleteIndexColumns(builder.OnTable(tableName));

        public MigrationDeleteIndexOptions WithOptions() => new DeleteIndexOptions(builder.WithOptions());
    }

    private sealed class DeleteIndexColumns(IDeleteIndexOnColumnOrInSchemaSyntax builder) : MigrationDeleteIndexColumnsOrSchema
    {
        public MigrationDeleteIndexColumns InSchema(string schemaName) => new DeleteIndexColumnsOnly(builder.InSchema(schemaName));

        public MigrationDeleteIndexOptions OnColumn(string columnName) => new DeleteIndexOptions(builder.OnColumn(columnName));

        public MigrationDeleteIndexOptions OnColumns(params string[] columnNames) => new DeleteIndexOptions(builder.OnColumns(columnNames));

        public MigrationDeleteIndexOptions WithOptions() => new DeleteIndexOptions(builder.WithOptions());
    }

    private sealed class DeleteIndexColumnsOnly(IDeleteIndexOnColumnSyntax builder) : MigrationDeleteIndexColumns
    {
        public MigrationDeleteIndexOptions OnColumn(string columnName) => new DeleteIndexOptions(builder.OnColumn(columnName));

        public MigrationDeleteIndexOptions OnColumns(params string[] columnNames) => new DeleteIndexOptions(builder.OnColumns(columnNames));

        public MigrationDeleteIndexOptions WithOptions() => new DeleteIndexOptions(builder.WithOptions());
    }

    private sealed class DeleteIndexOptions(IDeleteIndexOptionsSyntax builder) : MigrationDeleteIndexOptions
    {
        private readonly IDeleteIndexOptionsSyntax _builder = builder;
    }

    private sealed class DeleteConstraint(IDeleteConstraintOnTableSyntax builder) : MigrationDeleteConstraint
    {
        public MigrationDeleteConstraintOptions FromTable(string tableName) => new DeleteConstraintOptions(builder.FromTable(tableName));
    }

    private sealed class DeleteConstraintOptions(IDeleteConstraintInSchemaOptionsSyntax builder) : MigrationDeleteConstraintOptions
    {
        public MigrationDeleteConstraintOptions InSchema(string schemaName) => new DeleteConstraintOptions(builder.InSchema(schemaName));

        public void Column(string columnName) => builder.Column(columnName);

        public void Columns(params string[] columnNames) => builder.Columns(columnNames);
    }

    private sealed class DeleteDefaultConstraint(IDeleteDefaultConstraintOnTableSyntax builder) : MigrationDeleteDefaultConstraint
    {
        public MigrationDeleteDefaultColumnOrSchema OnTable(string tableName) => new DeleteDefaultColumnOrSchema(builder.OnTable(tableName));
    }

    private sealed class DeleteDefaultColumnOrSchema(IDeleteDefaultConstraintOnColumnOrInSchemaSyntax builder) : MigrationDeleteDefaultColumnOrSchema
    {
        public MigrationDeleteDefaultColumn InSchema(string schemaName) => new DeleteDefaultColumn(builder.InSchema(schemaName));

        public void OnColumn(string columnName) => builder.OnColumn(columnName);
    }

    private sealed class DeleteDefaultColumn(IDeleteDefaultConstraintOnColumnSyntax builder) : MigrationDeleteDefaultColumn
    {
        public void OnColumn(string columnName) => builder.OnColumn(columnName);
    }

    private sealed class DeleteNamedForeignKey(IDeleteForeignKeyOnTableSyntax builder) : MigrationDeleteNamedForeignKey
    {
        public MigrationDeleteInSchema OnTable(string foreignTableName) => new DeleteInSchema(builder.OnTable(foreignTableName));
    }

    private sealed class DeleteForeignKey(IDeleteForeignKeyFromTableSyntax builder) : MigrationDeleteForeignKey
    {
        public MigrationDeleteForeignColumnsOrSchema FromTable(string foreignTableName) => new DeleteForeignColumnsOrSchema(builder.FromTable(foreignTableName));
    }

    private sealed class DeleteForeignColumnsOrSchema(IDeleteForeignKeyForeignColumnOrInSchemaSyntax builder) : MigrationDeleteForeignColumnsOrSchema
    {
        public MigrationDeleteForeignColumns InSchema(string foreignSchemaName) => new DeleteForeignColumns(builder.InSchema(foreignSchemaName));

        public MigrationDeleteForeignKeyToTable ForeignColumn(string column) => new DeleteForeignKeyToTable(builder.ForeignColumn(column));

        public MigrationDeleteForeignKeyToTable ForeignColumns(params string[] columns) => new DeleteForeignKeyToTable(builder.ForeignColumns(columns));
    }

    private sealed class DeleteForeignColumns(IDeleteForeignKeyForeignColumnSyntax builder) : MigrationDeleteForeignColumns
    {
        public MigrationDeleteForeignKeyToTable ForeignColumn(string column) => new DeleteForeignKeyToTable(builder.ForeignColumn(column));

        public MigrationDeleteForeignKeyToTable ForeignColumns(params string[] columns) => new DeleteForeignKeyToTable(builder.ForeignColumns(columns));
    }

    private sealed class DeleteForeignKeyToTable(IDeleteForeignKeyToTableSyntax builder) : MigrationDeleteForeignKeyToTable
    {
        public MigrationDeletePrimaryColumns ToTable(string table) => new DeletePrimaryColumns(builder.ToTable(table));
    }

    private sealed class DeletePrimaryColumns(IDeleteForeignKeyPrimaryColumnSyntax builder) : MigrationDeletePrimaryColumns
    {
        public void PrimaryColumn(string column) => builder.PrimaryColumn(column);

        public void PrimaryColumns(params string[] columns) => builder.PrimaryColumns(columns);
    }
}

using System.Data;
using FluentMigrator.Builders.Create.ForeignKey;

namespace Laravel.Database.Internal;

internal sealed class CreateForeignKey(ICreateForeignKeyFromTableSyntax builder) : MigrationCreateForeignKey
{
    public MigrationCreateForeignColumnsOrSchema FromTable(string table) => new ForeignColumnsOrSchema(builder.FromTable(table));

    private sealed class ForeignColumnsOrSchema(ICreateForeignKeyForeignColumnOrInSchemaSyntax columns) : MigrationCreateForeignColumnsOrSchema
    {
        public MigrationCreateForeignColumns InSchema(string schemaName) => new ForeignColumnStage(columns.InSchema(schemaName));

        public MigrationCreateForeignKeyToTable ForeignColumn(string column) => new ToTableStage(columns.ForeignColumn(column));

        public MigrationCreateForeignKeyToTable ForeignColumns(params string[] names) => new ToTableStage(columns.ForeignColumns(names));
    }

    private sealed class ForeignColumnStage(ICreateForeignKeyForeignColumnSyntax columns) : MigrationCreateForeignColumns
    {
        public MigrationCreateForeignKeyToTable ForeignColumn(string column) => new ToTableStage(columns.ForeignColumn(column));

        public MigrationCreateForeignKeyToTable ForeignColumns(params string[] names) => new ToTableStage(columns.ForeignColumns(names));
    }

    private sealed class ToTableStage(ICreateForeignKeyToTableSyntax stage) : MigrationCreateForeignKeyToTable
    {
        public MigrationCreatePrimaryColumnsOrSchema ToTable(string table) => new PrimaryColumnsOrSchema(stage.ToTable(table));
    }

    private sealed class PrimaryColumnsOrSchema(ICreateForeignKeyPrimaryColumnOrInSchemaSyntax columns) : MigrationCreatePrimaryColumnsOrSchema
    {
        public MigrationCreatePrimaryColumns InSchema(string schemaName) => new PrimaryColumnStage(columns.InSchema(schemaName));

        public MigrationCreateForeignKeyCascade PrimaryColumn(string column) => new Cascade(columns.PrimaryColumn(column));

        public MigrationCreateForeignKeyCascade PrimaryColumns(params string[] names) => new Cascade(columns.PrimaryColumns(names));
    }

    private sealed class PrimaryColumnStage(ICreateForeignKeyPrimaryColumnSyntax columns) : MigrationCreatePrimaryColumns
    {
        public MigrationCreateForeignKeyCascade PrimaryColumn(string column) => new Cascade(columns.PrimaryColumn(column));

        public MigrationCreateForeignKeyCascade PrimaryColumns(params string[] names) => new Cascade(columns.PrimaryColumns(names));
    }

    private sealed class Cascade(ICreateForeignKeyCascadeSyntax stage) : MigrationCreateForeignKeyCascade
    {
        public MigrationCreateForeignKeyCascade OnDelete(Rule rule) => new Cascade(stage.OnDelete(rule));

        public MigrationCreateForeignKeyCascade OnUpdate(Rule rule) => new Cascade(stage.OnUpdate(rule));

        public void OnDeleteOrUpdate(Rule rule) => stage.OnDeleteOrUpdate(rule);
    }
}

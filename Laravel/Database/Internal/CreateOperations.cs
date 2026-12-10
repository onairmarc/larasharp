using FluentMigrator.Builders.Create;
using FluentMigrator.Builders.Create.Constraint;
using FluentMigrator.Builders.Create.Sequence;
using FluentMigrator.Builders.Create.Schema;

namespace Laravel.Database.Internal;

internal sealed class CreateOperations(ICreateExpressionRoot root) : MigrationCreate
{
    public MigrationCreateSchemaOptions Schema(string schemaName) => new CreateSchemaOptions(root.Schema(schemaName));

    public MigrationCreateTableStart Table(string tableName) => new CreateTableStart(root.Table(tableName));

    public MigrationCreateColumnOnTable Column(string columnName) => new CreateColumnOnTable(root.Column(columnName));

    public MigrationCreateForeignKey ForeignKey() => new CreateForeignKey(root.ForeignKey());

    public MigrationCreateForeignKey ForeignKey(string foreignKeyName) => new CreateForeignKey(root.ForeignKey(foreignKeyName));

    public MigrationCreateIndexForTable Index() => new CreateIndexForTable(root.Index());

    public MigrationCreateIndexForTable Index(string indexName) => new CreateIndexForTable(root.Index(indexName));

    public MigrationCreateConstraint PrimaryKey() => new CreateConstraint(root.PrimaryKey());

    public MigrationCreateConstraint PrimaryKey(string primaryKeyName) => new CreateConstraint(root.PrimaryKey(primaryKeyName));

    public MigrationCreateConstraint UniqueConstraint() => new CreateConstraint(root.UniqueConstraint());

    public MigrationCreateConstraint UniqueConstraint(string constraintName) => new CreateConstraint(root.UniqueConstraint(constraintName));

    public MigrationCreateSequenceInSchema Sequence(string sequenceName) => new CreateSequence(root.Sequence(sequenceName));

    private sealed class CreateConstraint(ICreateConstraintOnTableSyntax builder) : MigrationCreateConstraint
    {
        public MigrationCreateConstraintColumnsOrSchema OnTable(string tableName) => new CreateConstraintColumnsOrSchema(builder.OnTable(tableName));
    }

    private sealed class CreateConstraintColumnsOrSchema(ICreateConstraintWithSchemaOrColumnSyntax builder) : MigrationCreateConstraintColumnsOrSchema
    {
        public MigrationCreateConstraintColumns WithSchema(string schemaName) => new CreateConstraintColumns(builder.WithSchema(schemaName));

        public MigrationCreateConstraintOptions Column(string columnName) => new CreateConstraintOptions(builder.Column(columnName));

        public MigrationCreateConstraintOptions Columns(params string[] columnNames) => new CreateConstraintOptions(builder.Columns(columnNames));
    }

    private sealed class CreateConstraintColumns(ICreateConstraintColumnsSyntax builder) : MigrationCreateConstraintColumns
    {
        public MigrationCreateConstraintOptions Column(string columnName) => new CreateConstraintOptions(builder.Column(columnName));

        public MigrationCreateConstraintOptions Columns(params string[] columnNames) => new CreateConstraintOptions(builder.Columns(columnNames));
    }

    private sealed class CreateConstraintOptions(ICreateConstraintOptionsSyntax builder) : MigrationCreateConstraintOptions
    {
        private readonly ICreateConstraintOptionsSyntax _builder = builder;
    }

    private sealed class CreateSchemaOptions(ICreateSchemaOptionsSyntax builder) : MigrationCreateSchemaOptions
    {
        private readonly ICreateSchemaOptionsSyntax _builder = builder;
    }

    private sealed class CreateSequence(ICreateSequenceInSchemaSyntax builder) : MigrationCreateSequenceInSchema
    {
        public MigrationCreateSequence InSchema(string schemaName) => new CreateSequenceOptions(builder.InSchema(schemaName));

        public MigrationCreateSequence IncrementBy(long increment) => new CreateSequenceOptions(builder.IncrementBy(increment));

        public MigrationCreateSequence MinValue(long minValue) => new CreateSequenceOptions(builder.MinValue(minValue));

        public MigrationCreateSequence MaxValue(long maxValue) => new CreateSequenceOptions(builder.MaxValue(maxValue));

        public MigrationCreateSequence StartWith(long startWith) => new CreateSequenceOptions(builder.StartWith(startWith));

        public MigrationCreateSequence Cache(long value) => new CreateSequenceOptions(builder.Cache(value));

        public MigrationCreateSequence Cycle() => new CreateSequenceOptions(builder.Cycle());
    }

    private sealed class CreateSequenceOptions(ICreateSequenceSyntax builder) : MigrationCreateSequence
    {
        public MigrationCreateSequence IncrementBy(long increment) => new CreateSequenceOptions(builder.IncrementBy(increment));

        public MigrationCreateSequence MinValue(long minValue) => new CreateSequenceOptions(builder.MinValue(minValue));

        public MigrationCreateSequence MaxValue(long maxValue) => new CreateSequenceOptions(builder.MaxValue(maxValue));

        public MigrationCreateSequence StartWith(long startWith) => new CreateSequenceOptions(builder.StartWith(startWith));

        public MigrationCreateSequence Cache(long value) => new CreateSequenceOptions(builder.Cache(value));

        public MigrationCreateSequence Cycle() => new CreateSequenceOptions(builder.Cycle());
    }
}

using FluentMigrator.Builders;
using FluentMigrator.Builders.Alter;
using FluentMigrator.Builders.Alter.Column;
using FluentMigrator.Builders.Alter.Table;
using FluentMigrator.Builders.Create.Column;
using FluentMigrator.Infrastructure;

namespace Laravel.Database.Internal;

internal sealed class AlterOperations(IAlterExpressionRoot root) : MigrationAlter
{
    public MigrationAlterColumnOnTable Column(string columnName) => new AlterColumnOnTable(root.Column(columnName));
    public MigrationAlterTableStart Table(string tableName) => new AlterTableStart(root.Table(tableName));
}

internal class AlterTable(IAlterTableAddColumnOrAlterColumnSyntax builder) : MigrationAlterTable
{
    public MigrationColumnType<MigrationAlterTableColumnOptions> AddColumn(string name) => Column(builder.AddColumn(name));
    public MigrationColumnType<MigrationAlterTableColumnOptions> AlterColumn(string name) => Column(builder.AlterColumn(name));
    public void ToSchema(string name) => builder.ToSchema(name);

    private static MigrationColumnType<MigrationAlterTableColumnOptions> Column(IAlterTableColumnAsTypeSyntax builder) =>
        new ColumnType<IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax, MigrationAlterTableColumnOptions>(builder, value => new AlterTableColumnOptions(value));
}

internal class AlterTableSchema(IAlterTableAddColumnOrAlterColumnOrSchemaSyntax builder) : AlterTable(builder), MigrationAlterTableSchema
{
    public MigrationAlterTable InSchema(string schemaName) => new AlterTable(builder.InSchema(schemaName));
}

internal sealed class AlterTableStart(IAlterTableAddColumnOrAlterColumnOrSchemaOrDescriptionSyntax builder)
    : AlterTableSchema(builder), MigrationAlterTableStart
{
    public MigrationAlterTableSchema WithDescription(string description) => new AlterTableSchema(builder.WithDescription(description));
}

internal sealed class CreateColumnOnTable(ICreateColumnOnTableSyntax builder) : MigrationCreateColumnOnTable
{
    public MigrationCreateColumnTypeOrSchema OnTable(string tableName) => new CreateColumnType(builder.OnTable(tableName));
}

internal sealed class AlterColumnOnTable(IAlterColumnOnTableSyntax builder) : MigrationAlterColumnOnTable
{
    public MigrationAlterColumnTypeOrSchema OnTable(string tableName) => new AlterColumnType(builder.OnTable(tableName));
}

internal sealed class CreateColumnType(ICreateColumnAsTypeOrInSchemaSyntax builder)
    : ColumnType<ICreateColumnOptionSyntax, MigrationCreateColumnOptions>(builder, value => new CreateColumnOptions(value)),
        MigrationCreateColumnTypeOrSchema
{
    public MigrationColumnType<MigrationCreateColumnOptions> InSchema(string schemaName) =>
        new ColumnType<ICreateColumnOptionSyntax, MigrationCreateColumnOptions>(builder.InSchema(schemaName), value => new CreateColumnOptions(value));
}

internal sealed class AlterColumnType(IAlterColumnAsTypeOrInSchemaSyntax builder)
    : ColumnType<IAlterColumnOptionSyntax, MigrationAlterColumnOptions>(builder, value => new AlterColumnOptions(value)),
        MigrationAlterColumnTypeOrSchema
{
    public MigrationColumnType<MigrationAlterColumnOptions> InSchema(string schemaName) =>
        new ColumnType<IAlterColumnOptionSyntax, MigrationAlterColumnOptions>(builder.InSchema(schemaName), value => new AlterColumnOptions(value));
}

internal class ColumnType<TNext, TOptions>(IColumnTypeSyntax<TNext> builder, Func<TNext, TOptions> wrap) : MigrationColumnType<TOptions>
    where TNext : IFluentSyntax
{
    public TOptions AsColumnDataType(MigrationColumnDataType columnDataType) => wrap(builder.AsColumnDataType(new ColumnDataTypeAdapter(columnDataType)));
    public TOptions AsAnsiString() => wrap(builder.AsAnsiString());
    public TOptions AsAnsiString(string collationName) => wrap(builder.AsAnsiString(collationName));
    public TOptions AsAnsiString(int size) => wrap(builder.AsAnsiString(size));
    public TOptions AsAnsiString(int size, string collationName) => wrap(builder.AsAnsiString(size, collationName));
    public TOptions AsBinary() => wrap(builder.AsBinary());
    public TOptions AsBinary(int size) => wrap(builder.AsBinary(size));
    public TOptions AsByte() => wrap(builder.AsByte());
    public TOptions AsCurrency() => wrap(builder.AsCurrency());
    public TOptions AsDate() => wrap(builder.AsDate());
    public TOptions AsDateTime() => wrap(builder.AsDateTime());
    public TOptions AsDateTime2() => wrap(builder.AsDateTime2());
    public TOptions AsDateTimeOffset() => wrap(builder.AsDateTimeOffset());
    public TOptions AsDateTimeOffset(int precision) => wrap(builder.AsDateTimeOffset(precision));
    public TOptions AsDecimal() => wrap(builder.AsDecimal());
    public TOptions AsDouble() => wrap(builder.AsDouble());
    public TOptions AsGuid() => wrap(builder.AsGuid());
    public TOptions AsFixedLengthString(int size) => wrap(builder.AsFixedLengthString(size));
    public TOptions AsFixedLengthString(int size, string collationName) => wrap(builder.AsFixedLengthString(size, collationName));
    public TOptions AsFixedLengthAnsiString(int size) => wrap(builder.AsFixedLengthAnsiString(size));
    public TOptions AsFixedLengthAnsiString(int size, string collationName) => wrap(builder.AsFixedLengthAnsiString(size, collationName));
    public TOptions AsFloat() => wrap(builder.AsFloat());
    public TOptions AsInt16() => wrap(builder.AsInt16());
    public TOptions AsInt64() => wrap(builder.AsInt64());
    public TOptions AsInt32() => wrap(builder.AsInt32());
    public TOptions AsString() => wrap(builder.AsString());
    public TOptions AsString(int size) => wrap(builder.AsString(size));
    public TOptions AsString(string collationName) => wrap(builder.AsString(collationName));
    public TOptions AsString(int size, string collationName) => wrap(builder.AsString(size, collationName));
    public TOptions AsBoolean() => wrap(builder.AsBoolean());
    public TOptions AsDecimal(int size, int precision) => wrap(builder.AsDecimal(size, precision));
    public TOptions AsTime() => wrap(builder.AsTime());
    public TOptions AsXml() => wrap(builder.AsXml());
    public TOptions AsXml(int size) => wrap(builder.AsXml(size));
    public TOptions AsCustom(string customType) => wrap(builder.AsCustom(customType));
}

internal class ColumnOptions<TNext, TCascade, TOptions, TOwnedCascade>(
    IColumnOptionSyntax<TNext, TCascade> builder, Func<TNext, TOptions> wrap, Func<TCascade, TOwnedCascade> wrapCascade)
    : MigrationColumnOptions<TOptions, TOwnedCascade>
    where TNext : IFluentSyntax, IColumnOptionSyntax<TNext, TCascade>
    where TCascade : IFluentSyntax, IColumnOptionSyntax<TNext, TCascade>, IForeignKeyCascadeSyntax<TNext, TCascade>
{
    public TOptions Nullable() => wrap(builder.Nullable());
    public TOptions NotNullable() => wrap(builder.NotNullable());
    public TOptions WithDefaultValue(object value) => wrap(builder.WithDefaultValue(value));
    public TOptions WithDefault(MigrationSystemMethod method) => wrap(builder.WithDefault((FluentMigrator.SystemMethods)method));
    public TOptions WithColumnDescription(string description) => wrap(builder.WithColumnDescription(description));
    public TOptions WithColumnAdditionalDescription(string descriptionName, string description) => wrap(builder.WithColumnAdditionalDescription(descriptionName, description));
    public TOptions WithColumnAdditionalDescriptions(Dictionary<string, string> columnDescriptions) => wrap(builder.WithColumnAdditionalDescriptions(columnDescriptions));
    public TOptions Identity() => wrap(builder.Identity());
    public TOptions Indexed() => wrap(builder.Indexed());
    public TOptions Indexed(string indexName) => wrap(builder.Indexed(indexName));
    public TOptions PrimaryKey() => wrap(builder.PrimaryKey());
    public TOptions PrimaryKey(string primaryKeyName) => wrap(builder.PrimaryKey(primaryKeyName));
    public TOptions Computed(string expression, bool stored = false) => wrap(builder.Computed(expression, stored));
    public TOptions Unique() => wrap(builder.Unique());
    public TOptions Unique(string indexName) => wrap(builder.Unique(indexName));
    public TOwnedCascade ForeignKey() => wrapCascade(builder.ForeignKey());
    public TOwnedCascade ForeignKey(string primaryTableName, string primaryColumnName) => wrapCascade(builder.ForeignKey(primaryTableName, primaryColumnName));
    public TOwnedCascade ForeignKey(string foreignKeyName, string primaryTableName, string primaryColumnName) => wrapCascade(builder.ForeignKey(foreignKeyName, primaryTableName, primaryColumnName));
    public TOwnedCascade ForeignKey(string foreignKeyName, string primaryTableSchema, string primaryTableName, string primaryColumnName) => wrapCascade(builder.ForeignKey(foreignKeyName, primaryTableSchema, primaryTableName, primaryColumnName));
    public TOwnedCascade ReferencedBy(string foreignTableName, string foreignColumnName) => wrapCascade(builder.ReferencedBy(foreignTableName, foreignColumnName));
    public TOwnedCascade ReferencedBy(string foreignKeyName, string foreignTableName, string foreignColumnName) => wrapCascade(builder.ReferencedBy(foreignKeyName, foreignTableName, foreignColumnName));
    public TOwnedCascade ReferencedBy(string foreignKeyName, string foreignTableSchema, string foreignTableName, string foreignColumnName) => wrapCascade(builder.ReferencedBy(foreignKeyName, foreignTableSchema, foreignTableName, foreignColumnName));
}

internal class CreateColumnOptions(ICreateColumnOptionSyntax builder)
    : ColumnOptions<ICreateColumnOptionSyntax, ICreateColumnOptionOrForeignKeyCascadeSyntax, MigrationCreateColumnOptions, MigrationCreateColumnCascade>(
        builder, value => new CreateColumnOptions(value), value => new CreateColumnCascade(value)), MigrationCreateColumnOptions
{
    public MigrationCreateColumnOptions SetExistingRowsTo(object value) => new CreateColumnOptions(builder.SetExistingRowsTo(value));
}

internal sealed class CreateColumnCascade(ICreateColumnOptionOrForeignKeyCascadeSyntax builder)
    : CreateColumnOptions(builder), MigrationCreateColumnCascade
{
    public MigrationCreateColumnCascade OnDelete(System.Data.Rule rule) => new CreateColumnCascade(builder.OnDelete(rule));
    public MigrationCreateColumnCascade OnUpdate(System.Data.Rule rule) => new CreateColumnCascade(builder.OnUpdate(rule));
    public MigrationCreateColumnOptions OnDeleteOrUpdate(System.Data.Rule rule) => new CreateColumnOptions(builder.OnDeleteOrUpdate(rule));
}

internal class AlterColumnOptions(IAlterColumnOptionSyntax builder)
    : ColumnOptions<IAlterColumnOptionSyntax, IAlterColumnOptionOrForeignKeyCascadeSyntax, MigrationAlterColumnOptions, MigrationAlterColumnCascade>(
        builder, value => new AlterColumnOptions(value), value => new AlterColumnCascade(value)), MigrationAlterColumnOptions;

internal sealed class AlterColumnCascade(IAlterColumnOptionOrForeignKeyCascadeSyntax builder)
    : AlterColumnOptions(builder), MigrationAlterColumnCascade
{
    public MigrationAlterColumnCascade OnDelete(System.Data.Rule rule) => new AlterColumnCascade(builder.OnDelete(rule));
    public MigrationAlterColumnCascade OnUpdate(System.Data.Rule rule) => new AlterColumnCascade(builder.OnUpdate(rule));
    public MigrationAlterColumnOptions OnDeleteOrUpdate(System.Data.Rule rule) => new AlterColumnOptions(builder.OnDeleteOrUpdate(rule));
}

internal class AlterTableColumnOptions(IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax builder)
    : ColumnOptions<IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax, IAlterTableColumnOptionOrAddColumnOrAlterColumnOrForeignKeyCascadeSyntax,
        MigrationAlterTableColumnOptions, MigrationAlterTableColumnCascade>(
        builder, value => new AlterTableColumnOptions(value), value => new AlterTableColumnCascade(value)), MigrationAlterTableColumnOptions
{
    public MigrationAlterTableColumnOptions SetExistingRowsTo(object value) => new AlterTableColumnOptions(builder.SetExistingRowsTo(value));
    public MigrationColumnType<MigrationAlterTableColumnOptions> AddColumn(string name) =>
        new ColumnType<IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax, MigrationAlterTableColumnOptions>(builder.AddColumn(name), value => new AlterTableColumnOptions(value));
    public MigrationColumnType<MigrationAlterTableColumnOptions> AlterColumn(string name) =>
        new ColumnType<IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax, MigrationAlterTableColumnOptions>(builder.AlterColumn(name), value => new AlterTableColumnOptions(value));
    public void ToSchema(string name) => builder.ToSchema(name);
}

internal sealed class AlterTableColumnCascade(IAlterTableColumnOptionOrAddColumnOrAlterColumnOrForeignKeyCascadeSyntax builder)
    : AlterTableColumnOptions(builder), MigrationAlterTableColumnCascade
{
    public MigrationAlterTableColumnCascade OnDelete(System.Data.Rule rule) => new AlterTableColumnCascade(builder.OnDelete(rule));
    public MigrationAlterTableColumnCascade OnUpdate(System.Data.Rule rule) => new AlterTableColumnCascade(builder.OnUpdate(rule));
    public MigrationAlterTableColumnOptions OnDeleteOrUpdate(System.Data.Rule rule) => new AlterTableColumnOptions(builder.OnDeleteOrUpdate(rule));
}

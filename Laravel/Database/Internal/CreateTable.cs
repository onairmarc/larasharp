using System.Data;
using FluentMigrator;
using FluentMigrator.Builders.Create.Table;

namespace Laravel.Database.Internal;

internal class CreateTableColumns(ICreateTableWithColumnSyntax builder) : MigrationCreateTableColumns
{
    public MigrationCreateTableColumnType WithColumn(string name)
        => new CreateTableColumnType(builder.WithColumn(name));
}

internal class CreateTableSchema(ICreateTableWithColumnOrSchemaSyntax builder) : CreateTableColumns(builder), MigrationCreateTableSchema
{
    public MigrationCreateTableColumns InSchema(string schemaName)
        => new CreateTableColumns(builder.InSchema(schemaName));
}

internal sealed class CreateTableStart(ICreateTableWithColumnOrSchemaOrDescriptionSyntax builder) : CreateTableSchema(builder), MigrationCreateTableStart
{
    public MigrationCreateTableSchema WithDescription(string description)
        => new CreateTableSchema(builder.WithDescription(description));
}

internal sealed class CreateTableColumnType(ICreateTableColumnAsTypeSyntax builder) : MigrationCreateTableColumnType
{
    public MigrationCreateTableColumnOptions AsColumnDataType(MigrationColumnDataType columnDataType) =>
        new CreateTableColumnOptions(builder.AsColumnDataType(new ColumnDataTypeAdapter(columnDataType)));

    public MigrationCreateTableColumnOptions AsAnsiString()
        => new CreateTableColumnOptions(builder.AsAnsiString());

    public MigrationCreateTableColumnOptions AsAnsiString(string collationName)
        => new CreateTableColumnOptions(builder.AsAnsiString(collationName));

    public MigrationCreateTableColumnOptions AsAnsiString(int size)
        => new CreateTableColumnOptions(builder.AsAnsiString(size));

    public MigrationCreateTableColumnOptions AsAnsiString(int size, string collationName)
        => new CreateTableColumnOptions(builder.AsAnsiString(size, collationName));

    public MigrationCreateTableColumnOptions AsBinary()
        => new CreateTableColumnOptions(builder.AsBinary());

    public MigrationCreateTableColumnOptions AsBinary(int size)
        => new CreateTableColumnOptions(builder.AsBinary(size));

    public MigrationCreateTableColumnOptions AsByte()
        => new CreateTableColumnOptions(builder.AsByte());

    public MigrationCreateTableColumnOptions AsCurrency()
        => new CreateTableColumnOptions(builder.AsCurrency());

    public MigrationCreateTableColumnOptions AsDate()
        => new CreateTableColumnOptions(builder.AsDate());

    public MigrationCreateTableColumnOptions AsDateTime()
        => new CreateTableColumnOptions(builder.AsDateTime());

    public MigrationCreateTableColumnOptions AsDateTime2()
        => new CreateTableColumnOptions(builder.AsDateTime2());

    public MigrationCreateTableColumnOptions AsDateTimeOffset()
        => new CreateTableColumnOptions(builder.AsDateTimeOffset());

    public MigrationCreateTableColumnOptions AsDateTimeOffset(int precision)
        => new CreateTableColumnOptions(builder.AsDateTimeOffset(precision));

    public MigrationCreateTableColumnOptions AsDecimal()
        => new CreateTableColumnOptions(builder.AsDecimal());

    public MigrationCreateTableColumnOptions AsDouble()
        => new CreateTableColumnOptions(builder.AsDouble());

    public MigrationCreateTableColumnOptions AsGuid()
        => new CreateTableColumnOptions(builder.AsGuid());

    public MigrationCreateTableColumnOptions AsFixedLengthString(int size)
        => new CreateTableColumnOptions(builder.AsFixedLengthString(size));

    public MigrationCreateTableColumnOptions AsFixedLengthString(int size, string collationName)
        => new CreateTableColumnOptions(builder.AsFixedLengthString(size, collationName));

    public MigrationCreateTableColumnOptions AsFixedLengthAnsiString(int size)
        => new CreateTableColumnOptions(builder.AsFixedLengthAnsiString(size));

    public MigrationCreateTableColumnOptions AsFixedLengthAnsiString(int size, string collationName)
        => new CreateTableColumnOptions(builder.AsFixedLengthAnsiString(size, collationName));

    public MigrationCreateTableColumnOptions AsFloat()
        => new CreateTableColumnOptions(builder.AsFloat());

    public MigrationCreateTableColumnOptions AsInt16()
        => new CreateTableColumnOptions(builder.AsInt16());

    public MigrationCreateTableColumnOptions AsString(string collationName)
        => new CreateTableColumnOptions(builder.AsString(collationName));

    public MigrationCreateTableColumnOptions AsString(int size, string collationName)
        => new CreateTableColumnOptions(builder.AsString(size, collationName));

    public MigrationCreateTableColumnOptions AsTime()
        => new CreateTableColumnOptions(builder.AsTime());

    public MigrationCreateTableColumnOptions AsXml()
        => new CreateTableColumnOptions(builder.AsXml());

    public MigrationCreateTableColumnOptions AsXml(int size)
        => new CreateTableColumnOptions(builder.AsXml(size));

    public MigrationCreateTableColumnOptions AsCustom(string customType)
        => new CreateTableColumnOptions(builder.AsCustom(customType));

    public MigrationCreateTableColumnOptions AsInt64()
        => new CreateTableColumnOptions(builder.AsInt64());

    public MigrationCreateTableColumnOptions AsInt32()
        => new CreateTableColumnOptions(builder.AsInt32());

    public MigrationCreateTableColumnOptions AsString()
        => new CreateTableColumnOptions(builder.AsString());

    public MigrationCreateTableColumnOptions AsString(int size)
        => new CreateTableColumnOptions(builder.AsString(size));

    public MigrationCreateTableColumnOptions AsBoolean()
        => new CreateTableColumnOptions(builder.AsBoolean());

    public MigrationCreateTableColumnOptions AsDecimal(int size, int precision)
        => new CreateTableColumnOptions(builder.AsDecimal(size, precision));
}

internal class CreateTableColumnOptions(ICreateTableColumnOptionOrWithColumnSyntax builder) : CreateTableColumns(builder), MigrationCreateTableColumnOptions
{
    public MigrationCreateTableColumnOptions WithDefault(MigrationSystemMethod method)
        => new CreateTableColumnOptions(builder.WithDefault((SystemMethods)method));

    public MigrationCreateTableColumnCascade ForeignKey()
        => new CreateTableColumnCascade(builder.ForeignKey());

    public MigrationCreateTableColumnCascade ForeignKey(string primaryTableName, string primaryColumnName)
        => new CreateTableColumnCascade(builder.ForeignKey(primaryTableName, primaryColumnName));

    public MigrationCreateTableColumnCascade ForeignKey(string foreignKeyName, string primaryTableName, string primaryColumnName)
        => new CreateTableColumnCascade(builder.ForeignKey(foreignKeyName, primaryTableName, primaryColumnName));

    public MigrationCreateTableColumnCascade ForeignKey(string foreignKeyName, string primaryTableSchema, string primaryTableName, string primaryColumnName)
        => new CreateTableColumnCascade(builder.ForeignKey(foreignKeyName, primaryTableSchema, primaryTableName, primaryColumnName));

    public MigrationCreateTableColumnCascade ReferencedBy(string foreignTableName, string foreignColumnName)
        => new CreateTableColumnCascade(builder.ReferencedBy(foreignTableName, foreignColumnName));

    public MigrationCreateTableColumnCascade ReferencedBy(string foreignKeyName, string foreignTableName, string foreignColumnName)
        => new CreateTableColumnCascade(builder.ReferencedBy(foreignKeyName, foreignTableName, foreignColumnName));

    public MigrationCreateTableColumnCascade ReferencedBy(string foreignKeyName, string foreignTableSchema, string foreignTableName, string foreignColumnName)
        => new CreateTableColumnCascade(builder.ReferencedBy(foreignKeyName, foreignTableSchema, foreignTableName, foreignColumnName));

    public MigrationCreateTableColumnOptions WithColumnDescription(string description)
        => new CreateTableColumnOptions(builder.WithColumnDescription(description));

    public MigrationCreateTableColumnOptions WithColumnAdditionalDescription(string descriptionName, string description)
        => new CreateTableColumnOptions(builder.WithColumnAdditionalDescription(descriptionName, description));

    public MigrationCreateTableColumnOptions WithColumnAdditionalDescriptions(Dictionary<string, string> columnDescriptions)
        => new CreateTableColumnOptions(builder.WithColumnAdditionalDescriptions(columnDescriptions));

    public MigrationCreateTableColumnOptions Indexed()
        => new CreateTableColumnOptions(builder.Indexed());

    public MigrationCreateTableColumnOptions Indexed(string indexName)
        => new CreateTableColumnOptions(builder.Indexed(indexName));

    public MigrationCreateTableColumnOptions PrimaryKey(string primaryKeyName)
        => new CreateTableColumnOptions(builder.PrimaryKey(primaryKeyName));

    public MigrationCreateTableColumnOptions Computed(string expression, bool stored = false)
        => new CreateTableColumnOptions(builder.Computed(expression, stored));

    public MigrationCreateTableColumnOptions Unique()
        => new CreateTableColumnOptions(builder.Unique());

    public MigrationCreateTableColumnOptions Unique(string indexName)
        => new CreateTableColumnOptions(builder.Unique(indexName));

    public MigrationCreateTableColumnOptions Nullable()
        => new CreateTableColumnOptions(builder.Nullable());

    public MigrationCreateTableColumnOptions NotNullable()
        => new CreateTableColumnOptions(builder.NotNullable());

    public MigrationCreateTableColumnOptions PrimaryKey()
        => new CreateTableColumnOptions(builder.PrimaryKey());

    public MigrationCreateTableColumnOptions Identity()
        => new CreateTableColumnOptions(builder.Identity());

    public MigrationCreateTableColumnOptions WithDefaultValue(object value)
        => new CreateTableColumnOptions(builder.WithDefaultValue(value));
}

internal sealed class CreateTableColumnCascade(ICreateTableColumnOptionOrForeignKeyCascadeOrWithColumnSyntax builder) : CreateTableColumnOptions(builder), MigrationCreateTableColumnCascade
{
    public MigrationCreateTableColumnCascade OnDelete(Rule rule)
        => new CreateTableColumnCascade(builder.OnDelete(rule));

    public MigrationCreateTableColumnCascade OnUpdate(Rule rule)
        => new CreateTableColumnCascade(builder.OnUpdate(rule));

    public MigrationCreateTableColumnOptions OnDeleteOrUpdate(Rule rule)
        => new CreateTableColumnOptions(builder.OnDeleteOrUpdate(rule));
}
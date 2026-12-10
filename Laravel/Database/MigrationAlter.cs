namespace Laravel.Database;

public interface MigrationAlter
{
    MigrationAlterColumnOnTable Column(string columnName);
    MigrationAlterTableStart Table(string tableName);
}

public interface MigrationAlterTable
{
    MigrationColumnType<MigrationAlterTableColumnOptions> AddColumn(string name);
    MigrationColumnType<MigrationAlterTableColumnOptions> AlterColumn(string name);
    void ToSchema(string name);
}

public interface MigrationAlterTableSchema : MigrationAlterTable
{
    MigrationAlterTable InSchema(string schemaName);
}

public interface MigrationAlterTableStart : MigrationAlterTableSchema
{
    MigrationAlterTableSchema WithDescription(string description);
}

public interface MigrationCreateColumnOnTable
{
    MigrationCreateColumnTypeOrSchema OnTable(string tableName);
}

public interface MigrationAlterColumnOnTable
{
    MigrationAlterColumnTypeOrSchema OnTable(string tableName);
}

public interface MigrationCreateColumnTypeOrSchema : MigrationColumnType<MigrationCreateColumnOptions>
{
    MigrationColumnType<MigrationCreateColumnOptions> InSchema(string schemaName);
}

public interface MigrationAlterColumnTypeOrSchema : MigrationColumnType<MigrationAlterColumnOptions>
{
    MigrationColumnType<MigrationAlterColumnOptions> InSchema(string schemaName);
}

public interface MigrationColumnType<TOptions>
{
    TOptions AsColumnDataType(MigrationColumnDataType columnDataType);
    TOptions AsAnsiString();
    TOptions AsAnsiString(string collationName);
    TOptions AsAnsiString(int size);
    TOptions AsAnsiString(int size, string collationName);
    TOptions AsBinary();
    TOptions AsBinary(int size);
    TOptions AsByte();
    TOptions AsCurrency();
    TOptions AsDate();
    TOptions AsDateTime();
    TOptions AsDateTime2();
    TOptions AsDateTimeOffset();
    TOptions AsDateTimeOffset(int precision);
    TOptions AsDecimal();
    TOptions AsDouble();
    TOptions AsGuid();
    TOptions AsFixedLengthString(int size);
    TOptions AsFixedLengthString(int size, string collationName);
    TOptions AsFixedLengthAnsiString(int size);
    TOptions AsFixedLengthAnsiString(int size, string collationName);
    TOptions AsFloat();
    TOptions AsInt16();
    TOptions AsInt64();
    TOptions AsInt32();
    TOptions AsString();
    TOptions AsString(int size);
    TOptions AsString(string collationName);
    TOptions AsString(int size, string collationName);
    TOptions AsBoolean();
    TOptions AsDecimal(int size, int precision);
    TOptions AsTime();
    TOptions AsXml();
    TOptions AsXml(int size);
    TOptions AsCustom(string customType);
}

public interface MigrationColumnOptions<TOptions, TCascade>
{
    TOptions Nullable();
    TOptions NotNullable();
    TOptions WithDefaultValue(object value);
    TOptions WithDefault(MigrationSystemMethod method);
    TOptions WithColumnDescription(string description);
    TOptions WithColumnAdditionalDescription(string descriptionName, string description);
    TOptions WithColumnAdditionalDescriptions(Dictionary<string, string> columnDescriptions);
    TOptions Identity();
    TOptions Indexed();
    TOptions Indexed(string indexName);
    TOptions PrimaryKey();
    TOptions PrimaryKey(string primaryKeyName);
    TOptions Computed(string expression, bool stored = false);
    TOptions Unique();
    TOptions Unique(string indexName);
    TCascade ForeignKey();
    TCascade ForeignKey(string primaryTableName, string primaryColumnName);
    TCascade ForeignKey(string foreignKeyName, string primaryTableName, string primaryColumnName);
    TCascade ForeignKey(string foreignKeyName, string primaryTableSchema, string primaryTableName, string primaryColumnName);
    TCascade ReferencedBy(string foreignTableName, string foreignColumnName);
    TCascade ReferencedBy(string foreignKeyName, string foreignTableName, string foreignColumnName);
    TCascade ReferencedBy(string foreignKeyName, string foreignTableSchema, string foreignTableName, string foreignColumnName);
}

public interface MigrationColumnCascade<TOptions, TCascade> : MigrationColumnOptions<TOptions, TCascade>
{
    TCascade OnDelete(System.Data.Rule rule);
    TCascade OnUpdate(System.Data.Rule rule);
    TOptions OnDeleteOrUpdate(System.Data.Rule rule);
}

public interface MigrationCreateColumnOptions : MigrationColumnOptions<MigrationCreateColumnOptions, MigrationCreateColumnCascade>
{
    MigrationCreateColumnOptions SetExistingRowsTo(object value);
}

public interface MigrationCreateColumnCascade : MigrationCreateColumnOptions, MigrationColumnCascade<MigrationCreateColumnOptions, MigrationCreateColumnCascade>;

public interface MigrationAlterColumnOptions : MigrationColumnOptions<MigrationAlterColumnOptions, MigrationAlterColumnCascade>;

public interface MigrationAlterColumnCascade : MigrationAlterColumnOptions, MigrationColumnCascade<MigrationAlterColumnOptions, MigrationAlterColumnCascade>;

public interface MigrationAlterTableColumnOptions : MigrationAlterTable, MigrationColumnOptions<MigrationAlterTableColumnOptions, MigrationAlterTableColumnCascade>
{
    MigrationAlterTableColumnOptions SetExistingRowsTo(object value);
}

public interface MigrationAlterTableColumnCascade : MigrationAlterTableColumnOptions, MigrationColumnCascade<MigrationAlterTableColumnOptions, MigrationAlterTableColumnCascade>;

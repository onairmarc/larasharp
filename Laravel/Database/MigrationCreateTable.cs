namespace Laravel.Database;

public interface MigrationCreateTableColumns
{
    MigrationCreateTableColumnType WithColumn(string name);
}

public interface MigrationCreateTableSchema : MigrationCreateTableColumns
{
    MigrationCreateTableColumns InSchema(string schemaName);
}

public interface MigrationCreateTableStart : MigrationCreateTableSchema
{
    MigrationCreateTableSchema WithDescription(string description);
}

public interface MigrationCreateTableColumnType
{
    MigrationCreateTableColumnOptions AsColumnDataType(MigrationColumnDataType columnDataType);
    MigrationCreateTableColumnOptions AsAnsiString();
    MigrationCreateTableColumnOptions AsAnsiString(string collationName);
    MigrationCreateTableColumnOptions AsAnsiString(int size);
    MigrationCreateTableColumnOptions AsAnsiString(int size, string collationName);
    MigrationCreateTableColumnOptions AsBinary();
    MigrationCreateTableColumnOptions AsBinary(int size);
    MigrationCreateTableColumnOptions AsByte();
    MigrationCreateTableColumnOptions AsCurrency();
    MigrationCreateTableColumnOptions AsDate();
    MigrationCreateTableColumnOptions AsDateTime();
    MigrationCreateTableColumnOptions AsDateTime2();
    MigrationCreateTableColumnOptions AsDateTimeOffset();
    MigrationCreateTableColumnOptions AsDateTimeOffset(int precision);
    MigrationCreateTableColumnOptions AsDecimal();
    MigrationCreateTableColumnOptions AsDouble();
    MigrationCreateTableColumnOptions AsGuid();
    MigrationCreateTableColumnOptions AsFixedLengthString(int size);
    MigrationCreateTableColumnOptions AsFixedLengthString(int size, string collationName);
    MigrationCreateTableColumnOptions AsFixedLengthAnsiString(int size);
    MigrationCreateTableColumnOptions AsFixedLengthAnsiString(int size, string collationName);
    MigrationCreateTableColumnOptions AsFloat();
    MigrationCreateTableColumnOptions AsInt16();
    MigrationCreateTableColumnOptions AsString(string collationName);
    MigrationCreateTableColumnOptions AsString(int size, string collationName);
    MigrationCreateTableColumnOptions AsTime();
    MigrationCreateTableColumnOptions AsXml();
    MigrationCreateTableColumnOptions AsXml(int size);
    MigrationCreateTableColumnOptions AsCustom(string customType);

    MigrationCreateTableColumnOptions AsInt64();

    MigrationCreateTableColumnOptions AsInt32();

    MigrationCreateTableColumnOptions AsString();

    MigrationCreateTableColumnOptions AsString(int size);

    MigrationCreateTableColumnOptions AsBoolean();

    MigrationCreateTableColumnOptions AsDecimal(int size, int precision);
}

public interface MigrationColumnDataType
{
    System.Data.DbType? Type { get; set; }

    int? Size { get; set; }

    int? Precision { get; set; }

    string? CollationName { get; set; }

    string? CustomType { get; set; }

    string? Expression { get; set; }

    bool ExpressionStored { get; set; }
}

public interface MigrationCreateTableColumnOptions : MigrationCreateTableColumns
{
    MigrationCreateTableColumnOptions WithDefault(MigrationSystemMethod method);
    MigrationCreateTableColumnCascade ForeignKey();
    MigrationCreateTableColumnCascade ForeignKey(string primaryTableName, string primaryColumnName);
    MigrationCreateTableColumnCascade ForeignKey(string foreignKeyName, string primaryTableName, string primaryColumnName);
    MigrationCreateTableColumnCascade ForeignKey(string foreignKeyName, string primaryTableSchema, string primaryTableName, string primaryColumnName);
    MigrationCreateTableColumnCascade ReferencedBy(string foreignTableName, string foreignColumnName);
    MigrationCreateTableColumnCascade ReferencedBy(string foreignKeyName, string foreignTableName, string foreignColumnName);
    MigrationCreateTableColumnCascade ReferencedBy(string foreignKeyName, string foreignTableSchema, string foreignTableName, string foreignColumnName);

    MigrationCreateTableColumnOptions WithColumnDescription(string description);
    MigrationCreateTableColumnOptions WithColumnAdditionalDescription(string descriptionName, string description);
    MigrationCreateTableColumnOptions WithColumnAdditionalDescriptions(Dictionary<string, string> columnDescriptions);
    MigrationCreateTableColumnOptions Indexed();
    MigrationCreateTableColumnOptions Indexed(string indexName);
    MigrationCreateTableColumnOptions PrimaryKey(string primaryKeyName);
    MigrationCreateTableColumnOptions Computed(string expression, bool stored = false);
    MigrationCreateTableColumnOptions Unique();
    MigrationCreateTableColumnOptions Unique(string indexName);

    MigrationCreateTableColumnOptions Nullable();

    MigrationCreateTableColumnOptions NotNullable();

    MigrationCreateTableColumnOptions PrimaryKey();

    MigrationCreateTableColumnOptions Identity();

    MigrationCreateTableColumnOptions WithDefaultValue(object value);
}

public interface MigrationCreateTableColumnCascade : MigrationCreateTableColumnOptions
{
    MigrationCreateTableColumnCascade OnDelete(System.Data.Rule rule);

    MigrationCreateTableColumnCascade OnUpdate(System.Data.Rule rule);

    MigrationCreateTableColumnOptions OnDeleteOrUpdate(System.Data.Rule rule);
}

public enum MigrationSystemMethod
{
    NewGuid,
    NewSequentialId,
    CurrentDateTime,
    CurrentDateTimeOffset,
    CurrentUTCDateTime,
    CurrentUser
}

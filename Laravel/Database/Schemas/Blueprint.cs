using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Laravel.Database.Schemas;

public sealed class Blueprint
{
    private const string SqliteProvider = "Microsoft.EntityFrameworkCore.Sqlite";
    private const string MySqlProvider = "Pomelo.EntityFrameworkCore.MySql";
    private const string SqliteAutoincrement = "Sqlite:Autoincrement";
    private const string MySqlValueGenerationStrategy = "MySql:ValueGenerationStrategy";
    private const int MySqlIdentityColumn = 1;
    private readonly string? _provider;

    internal Blueprint(string name, string? provider)
    {
        NativeOperation = new CreateTableOperation { Name = name };
        _provider = provider;
    }

    public CreateTableOperation NativeOperation { get; }
    internal List<CreateIndexOperation> Indexes { get; } = [];

    public Column Int(string name)
        => Add(name, typeof(int));
    public Column Long(string name)
        => Add(name, typeof(long));
    public Column DateTime(string name)
        => Add(name, typeof(DateTime));

    public Column String(string name, int length = 255)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        var column = Add(name, typeof(string));
        column.NativeOperation.MaxLength = length;

        return column;
    }

    public Column Id()
    {
        if (_provider is not (SqliteProvider or MySqlProvider))
        {
            throw new NotSupportedException($"Identity columns are not supported for provider '{_provider}'.");
        }

        var column = Long("id");
        column.Annotation(_provider == SqliteProvider ? SqliteAutoincrement : MySqlValueGenerationStrategy,
            _provider == SqliteProvider ? true : MySqlIdentityColumn);
        NativeOperation.PrimaryKey = new AddPrimaryKeyOperation { Name = $"PK_{NativeOperation.Name}", Table = NativeOperation.Name, Columns = ["id"] };

        return column;
    }

    public void Timestamps()
    {
        DateTime("created_at").Nullable();
        DateTime("updated_at").Nullable();
    }

    private Column Add(string name, Type type)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var operation = new AddColumnOperation { Name = name, Table = NativeOperation.Name, ClrType = type };
        NativeOperation.Columns.Add(operation);

        return new Column(operation, Indexes);
    }
}

public sealed class Column
{
    private readonly List<CreateIndexOperation> _indexes;

    internal Column(AddColumnOperation operation, List<CreateIndexOperation> indexes)
    {
        NativeOperation = operation;
        _indexes = indexes;
    }

    public AddColumnOperation NativeOperation { get; }

    public Column Nullable()
    {
        NativeOperation.IsNullable = true;

        return this;
    }

    public Column Unique(string? name = null)
    {
        if (name is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
        }

        _indexes.Add(new CreateIndexOperation
        {
            Name = name ?? $"IX_{NativeOperation.Table}_{NativeOperation.Name}",
            Table = NativeOperation.Table,
            Columns = [NativeOperation.Name],
            IsUnique = true
        });

        return this;
    }

    public Column Annotation(string name, object value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        NativeOperation.AddAnnotation(name, value);

        return this;
    }
}
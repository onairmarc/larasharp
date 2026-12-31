using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Migrations.Operations.Builders;

namespace LaraSharp.Database.Schemas;

public sealed class TableBlueprint
{
    private readonly MigrationBuilder _builder;
    private readonly string _name;

    internal TableBlueprint(string name, MigrationBuilder builder)
    {
        _name = name;
        _builder = builder;
    }

    public OperationBuilder<DropColumnOperation> DropColumn(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return _builder.DropColumn(name, _name);
    }

    public OperationBuilder<RenameColumnOperation> RenameColumn(string name, string newName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);

        return _builder.RenameColumn(name, _name, newName);
    }

    public OperationBuilder<CreateIndexOperation> Index(string name, string[] columns, bool unique = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ValidateColumns(columns);

        return _builder.CreateIndex(name, _name, columns, unique: unique);
    }

    public OperationBuilder<DropIndexOperation> DropIndex(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return _builder.DropIndex(name, _name);
    }

    public OperationBuilder<AddPrimaryKeyOperation> PrimaryKey(string name, string[] columns)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ValidateColumns(columns);

        return _builder.AddPrimaryKey(name, _name, columns);
    }

    public OperationBuilder<DropPrimaryKeyOperation> DropPrimaryKey(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return _builder.DropPrimaryKey(name, _name);
    }

    public OperationBuilder<AddUniqueConstraintOperation> UniqueConstraint(string name, string[] columns)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ValidateColumns(columns);

        return _builder.AddUniqueConstraint(name, _name, columns);
    }

    public OperationBuilder<DropUniqueConstraintOperation> DropUniqueConstraint(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return _builder.DropUniqueConstraint(name, _name);
    }

    public OperationBuilder<AddForeignKeyOperation> ForeignKey(
        string name,
        string[] columns,
        string principalTable,
        string[] principalColumns,
        (ReferentialAction OnUpdate, ReferentialAction OnDelete) actions = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ValidateColumns(columns);
        ArgumentException.ThrowIfNullOrWhiteSpace(principalTable);
        ValidateColumns(principalColumns);

        if (columns.Length != principalColumns.Length)
        {
            throw new ArgumentException("Foreign key and principal column counts must match.", nameof(principalColumns));
        }

        return _builder.AddForeignKey(name, _name, columns, principalTable, principalColumns: principalColumns,
            onUpdate: actions.OnUpdate, onDelete: actions.OnDelete);
    }

    public OperationBuilder<DropForeignKeyOperation> DropForeignKey(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return _builder.DropForeignKey(name, _name);
    }

    private static void ValidateColumns(string[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);

        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        foreach (var column in columns)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(column);
        }
    }
}
using Microsoft.EntityFrameworkCore.Migrations;

namespace Laravel.Database.Schemas;

public sealed class Schema(MigrationBuilder nativeBuilder)
{
    public MigrationBuilder NativeBuilder { get; } = nativeBuilder ?? throw new ArgumentNullException(nameof(nativeBuilder));

    public void Create(string name, Action<Blueprint> callback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(callback);
        var blueprint = new Blueprint(name);
        callback(blueprint);

        if (blueprint.NativeOperation.Columns.Count == 0)
        {
            throw new InvalidOperationException("A table must contain at least one column.");
        }

        foreach (var column in blueprint.NativeOperation.Columns)
        {
            if (column[SchemaAnnotations.GeneratedIdentity] is not true)
            {
                continue;
            }

            if (NativeBuilder.ActiveProvider == "Microsoft.EntityFrameworkCore.Sqlite" && column.FindAnnotation("Sqlite:Autoincrement") is null)
            {
                column.AddAnnotation("Sqlite:Autoincrement", true);
            }
            else if (NativeBuilder.ActiveProvider == "Pomelo.EntityFrameworkCore.MySql" && column.FindAnnotation(MySqlAnnotations.ValueGenerationStrategy) is null)
            {
                column.AddAnnotation(MySqlAnnotations.ValueGenerationStrategy, 1);
            }
        }

        NativeBuilder.Operations.Add(blueprint.NativeOperation);
        NativeBuilder.Operations.AddRange(blueprint.Indexes);
    }

    public void Drop(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        NativeBuilder.DropTable(name);
    }

    public void Rename(string name, string newName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);
        NativeBuilder.RenameTable(name, newName: newName);
    }

    public void Table(string name, Action<TableBlueprint> callback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(callback);
        callback(new TableBlueprint(name, NativeBuilder));
    }
}

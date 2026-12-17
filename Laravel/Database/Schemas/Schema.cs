using Microsoft.EntityFrameworkCore.Migrations;

namespace Laravel.Database.Schemas;

public sealed class Schema(MigrationBuilder nativeBuilder)
{
    public MigrationBuilder NativeBuilder { get; } = nativeBuilder ?? throw new ArgumentNullException(nameof(nativeBuilder));

    public void Create(string name, Action<Blueprint> callback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(callback);
        var blueprint = new Blueprint(name, NativeBuilder.ActiveProvider);
        callback(blueprint);

        if (blueprint.NativeOperation.Columns.Count == 0)
        {
            throw new InvalidOperationException("A table must contain at least one column.");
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
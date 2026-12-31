using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace LaraSharp.Tests.TestSupport;

public sealed class RecordingDatabaseProvider : IDatabaseProvider
{
    private readonly MySqlDatabaseProvider _inner = new();
    public List<string> Calls { get; } = [];
    public List<string> IdentityTables { get; } = [];

    public string EfProviderName
        => _inner.EfProviderName;

    public Task<bool> HistoryExistsAsync(DbContext context, CancellationToken cancellationToken)
    {
        Calls.Add("exists");

        return _inner.HistoryExistsAsync(context, cancellationToken);
    }

    public Task EnsureHistoryTableAsync(DbContext context, IReadOnlyList<MigrationOperation> operations, CancellationToken cancellationToken)
    {
        Calls.Add("history");
        Translate(operations);

        return _inner.EnsureHistoryTableAsync(context, operations, cancellationToken);
    }

    public Task PreflightAsync(DbContext context, IReadOnlyList<(string Name, Migration Migration)> migrations, bool up, CancellationToken cancellationToken)
    {
        Calls.Add(up ? "preflight up" : "preflight down");

        foreach (var (_, migration) in migrations)
        {
            if (migration.ActiveProvider != EfProviderName)
            {
                throw new InvalidOperationException("Migration has the wrong active provider.");
            }
        }

        return _inner.PreflightAsync(context, migrations, up, cancellationToken);
    }

    public Task ExecuteAsync(DbContext context, IReadOnlyList<MigrationOperation> operations, CancellationToken cancellationToken)
    {
        Calls.Add("execute");
        Translate(operations);

        return _inner.ExecuteAsync(context, operations, cancellationToken);
    }

    private void Translate(IReadOnlyList<MigrationOperation> operations)
    {
        foreach (var table in operations.OfType<CreateTableOperation>())
        foreach (var column in table.Columns)
        {
            if (column[SchemaAnnotations.GeneratedIdentity] is true)
            {
                IdentityTables.Add(table.Name);
                column.RemoveAnnotation("MySql:ValueGenerationStrategy");
                column.AddAnnotation("MySql:ValueGenerationStrategy", 1);
            }
        }
    }
}
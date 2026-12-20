using Microsoft.EntityFrameworkCore.Migrations.Operations;
using MySqlConnector;

namespace Laravel.Database.Migrations;

public sealed partial class MigrationRunner
{
    private async Task CreateHistoryTableAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ExecuteOperationsAsync(HistoryTableOperations(MySqlProvider), cancellationToken);
        }
        catch (MySqlException error) when (error.Number == 1050)
        {
        }
    }

    private async Task CheckProcedureCollisionsAsync(
        IEnumerable<(MigrationRegistration Entry, Migration Migration)> migrations, bool up, CancellationToken cancellationToken)
    {
        await using var command = CreateCommand("""
            SELECT routine_name FROM information_schema.routines
            WHERE routine_schema = DATABASE() AND routine_type = 'PROCEDURE'
              AND routine_name IN ('POMELO_BEFORE_DROP_PRIMARY_KEY', 'POMELO_AFTER_ADD_PRIMARY_KEY')
            """);
        var collisions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                collisions.Add(reader.GetString(0));
            }
        }

        if (collisions.Count == 0)
        {
            return;
        }

        foreach (var (entry, migration) in migrations)
        {
            var operations = GetOperations(entry, migration, up);
            foreach (var operation in operations)
            {
                var name = operation switch
                {
                    DropPrimaryKeyOperation => "POMELO_BEFORE_DROP_PRIMARY_KEY",
                    AddPrimaryKeyOperation => "POMELO_AFTER_ADD_PRIMARY_KEY",
                    _ => null
                };
                if (name is not null && collisions.Contains(name))
                {
                    throw new InvalidOperationException(
                        $"Migration '{entry.Name}' {(up ? "Up" : "Down")} cannot run: procedure '{name}' already exists. Rename or remove it before retrying.");
                }
            }
        }
    }

    private static IReadOnlyList<MigrationOperation> GetOperations(MigrationRegistration entry, Migration migration, bool up)
    {
        try
        {
            migration.ActiveProvider = MySqlProvider;
            return up ? migration.UpOperations : migration.DownOperations;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (NotSupportedException error)
        {
            throw new NotSupportedException($"Migration '{entry.Name}' {(up ? "Up" : "Down")} failed.", error);
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"Migration '{entry.Name}' {(up ? "Up" : "Down")} failed.", error);
        }
    }
}

using System.Data.Common;
using System.Runtime.ExceptionServices;
using Laravel.Database.Schemas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Laravel.Database.Migrations;

public sealed partial class MigrationRunner(DbContext context, MigrationRegistry registry)
{
    private const string MySqlProvider = "Pomelo.EntityFrameworkCore.MySql";

    public async Task<int> MigrateAsync(CancellationToken cancellationToken = default)
    {
        CheckProvider();
        var migrations = CreateMigrations();
        return await WithConnectionAsync(async () =>
        {
            var historyExists = await HistoryExistsAsync(cancellationToken);
            var history = historyExists ? await ReadHistoryAsync(cancellationToken) : [];
            var applied = history.Select(row => row.Name).ToHashSet(StringComparer.Ordinal);
            var pending = registry.Registrations.Where(entry => !applied.Contains(entry.Name)).ToArray();
            await CheckProcedureCollisionsAsync(pending.Select(entry => (entry, migrations[entry.Name])), true, cancellationToken);
            if (!historyExists)
            {
                await CreateHistoryTableAsync(cancellationToken);
            }
            if (pending.Length == 0)
            {
                return 0;
            }

            var batch = checked(history.Select(row => row.Batch).DefaultIfEmpty(0).Max() + 1);
            foreach (var entry in pending)
            {
                await RunMigrationAsync(entry, migrations[entry.Name], batch, null, cancellationToken);
            }

            return pending.Length;
        }, cancellationToken);
    }

    public async Task<int> RollbackAsync(CancellationToken cancellationToken = default)
    {
        CheckProvider();
        var migrations = CreateMigrations();
        return await WithConnectionAsync(async () =>
        {
            if (!await HistoryExistsAsync(cancellationToken))
            {
                return 0;
            }

            var history = await ReadHistoryAsync(cancellationToken);
            if (history.Count == 0)
            {
                return 0;
            }

            var batch = history.Max(row => row.Batch);
            var registrations = registry.Registrations.ToDictionary(entry => entry.Name, StringComparer.Ordinal);
            var latest = history.Where(row => row.Batch == batch).OrderByDescending(row => row.Id).ToArray();
            foreach (var row in latest)
            {
                if (!registrations.ContainsKey(row.Name))
                {
                    throw new InvalidOperationException($"Cannot roll back migration '{row.Name}': its registration is missing.");
                }
            }

            await CheckProcedureCollisionsAsync(latest.Select(row => (registrations[row.Name], migrations[row.Name])), false, cancellationToken);
            foreach (var row in latest)
            {
                await RunMigrationAsync(registrations[row.Name], migrations[row.Name], null, row.Id, cancellationToken);
            }

            return latest.Length;
        }, cancellationToken);
    }

    private void CheckProvider()
    {
        if (context.Database.ProviderName != MySqlProvider)
        {
            throw new NotSupportedException($"MigrationRunner supports only Pomelo MySQL; configured provider is '{context.Database.ProviderName ?? "(none)"}'.");
        }
    }

    private Dictionary<string, Migration> CreateMigrations()
        => registry.Registrations.ToDictionary(entry => entry.Name, entry => entry.CreateMigration(), StringComparer.Ordinal);

    private static IReadOnlyList<MigrationOperation> HistoryTableOperations(string provider)
    {
        var builder = new MigrationBuilder(provider);
        new Schema(builder).Create("migrations", table =>
        {
            table.Id();
            table.String("migration").NativeOperation.MaxLength = null;
            table.Int("batch");
        });
        return builder.Operations;
    }

    private async Task<T> WithConnectionAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        await context.Database.OpenConnectionAsync(cancellationToken);
        Exception? failure = null;
        T result = default!;
        try
        {
            result = await action();
        }
        catch (Exception error)
        {
            failure = error;
        }

        try
        {
            await context.Database.CloseConnectionAsync();
        }
        catch (Exception cleanup) when (failure is not null)
        {
            throw new AggregateException("Migration operation and connection cleanup failed.", failure, cleanup);
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }

        return result;
    }

    private async Task<bool> HistoryExistsAsync(CancellationToken cancellationToken)
        => Convert.ToInt64(await ScalarAsync("""
            SELECT COUNT(*) FROM information_schema.tables
            WHERE table_schema = DATABASE() AND table_name = 'migrations'
            """, cancellationToken)) != 0;

    private async Task RunMigrationAsync(MigrationRegistration entry, Migration migration, int? batch, long? historyId, CancellationToken cancellationToken)
    {
        var up = batch.HasValue;
        try
        {
            migration.ActiveProvider = MySqlProvider;
            var operations = up ? migration.UpOperations : migration.DownOperations;
            await ExecuteOperationsAsync(operations, cancellationToken);

            if (batch.HasValue)
            {
                await ExecuteAsync("INSERT INTO `migrations` (`migration`, `batch`) VALUES (@name, @batch)", cancellationToken,
                    ("@name", entry.Name), ("@batch", batch.Value));
            }
            else
            {
                await ExecuteAsync("DELETE FROM `migrations` WHERE `id` = @id", cancellationToken, ("@id", historyId!.Value));
            }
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
            throw new InvalidOperationException(
                $"Migration '{entry.Name}' {(up ? "Up" : "Down")} failed. MySQL DDL may have committed; inspect the schema and migrations history before retrying.",
                error);
        }
    }

    private async Task ExecuteOperationsAsync(IReadOnlyList<MigrationOperation> operations, CancellationToken cancellationToken)
    {
        var commands = context.GetService<IMigrationsSqlGenerator>().Generate(operations);
        var dropKey = operations.Any(operation => operation is DropPrimaryKeyOperation);
        var addKey = operations.Any(operation => operation is AddPrimaryKeyOperation);
        var createdDropKey = false;
        var createdAddKey = false;
        Exception? failure = null;
        try
        {
            if (dropKey || addKey)
            {
                await ExecuteAsync("SET @larasharp_identity_columns = JSON_ARRAY()", cancellationToken);
            }
            if (dropKey)
            {
                await ExecuteAsync(DropPrimaryKeyProcedure, cancellationToken);
                createdDropKey = true;
            }
            if (addKey)
            {
                await ExecuteAsync(AddPrimaryKeyProcedure, cancellationToken);
                createdAddKey = true;
            }

            var connection = context.GetService<IRelationalConnection>();
            foreach (var command in commands)
            {
                await command.ExecuteNonQueryAsync(connection, cancellationToken: cancellationToken);
            }
        }
        catch (Exception error)
        {
            failure = error;
        }

        foreach (var procedure in new[]
                 {
                     (Enabled: createdDropKey, Name: "POMELO_BEFORE_DROP_PRIMARY_KEY"),
                     (Enabled: createdAddKey, Name: "POMELO_AFTER_ADD_PRIMARY_KEY")
                 })
        {
            if (!procedure.Enabled)
            {
                continue;
            }

            try
            {
                await ExecuteAsync($"DROP PROCEDURE IF EXISTS `{procedure.Name}`", CancellationToken.None);
            }
            catch (Exception cleanup)
            {
                failure = failure is null ? cleanup : new AggregateException("Migration and procedure cleanup failed.", failure, cleanup);
            }
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private async Task<List<HistoryRow>> ReadHistoryAsync(CancellationToken cancellationToken)
    {
        await using var command = CreateCommand("SELECT `id`, `migration`, `batch` FROM `migrations`");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<HistoryRow>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new HistoryRow(reader.GetInt64(0), reader.GetString(1), reader.GetInt32(2)));
        }

        return rows;
    }

    private async Task ExecuteAsync(string sql, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
    {
        await using var command = CreateCommand(sql, parameters);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<object?> ScalarAsync(string sql, CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(sql);
        return await command.ExecuteScalarAsync(cancellationToken);
    }

    private DbCommand CreateCommand(string sql, params (string Name, object Value)[] parameters)
    {
        var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        return command;
    }

    private sealed record HistoryRow(long Id, string Name, int Batch);

    private const string DropPrimaryKeyProcedure = """
        CREATE PROCEDURE `POMELO_BEFORE_DROP_PRIMARY_KEY`(IN schema_name_arg VARCHAR(255), IN table_name_arg VARCHAR(255))
        BEGIN
            DECLARE column_name_value VARCHAR(255);
            DECLARE column_type_value VARCHAR(255);
            DECLARE column_comment_value TEXT;
            DECLARE column_extra_value VARCHAR(255);
            SELECT COLUMN_NAME, COLUMN_TYPE, COLUMN_COMMENT, EXTRA INTO column_name_value, column_type_value, column_comment_value, column_extra_value
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = IFNULL(schema_name_arg, DATABASE()) AND TABLE_NAME = table_name_arg
              AND LOCATE('auto_increment', EXTRA) > 0 AND COLUMN_KEY = 'PRI' LIMIT 1;
            IF column_name_value IS NOT NULL THEN
                SET @larasharp_identity_columns = JSON_ARRAY_APPEND(@larasharp_identity_columns, '$',
                    JSON_ARRAY(IFNULL(schema_name_arg, DATABASE()), table_name_arg, column_name_value));
                SET @migration_sql = CONCAT('ALTER TABLE `', REPLACE(IFNULL(schema_name_arg, DATABASE()), '`', '``'), '`.`',
                    REPLACE(table_name_arg, '`', '``'), '` MODIFY COLUMN `', REPLACE(column_name_value, '`', '``'), '` ', column_type_value,
                    ' NOT NULL', IF(column_extra_value LIKE '%INVISIBLE%', ' INVISIBLE', ''), ' COMMENT ', QUOTE(column_comment_value));
                PREPARE migration_statement FROM @migration_sql;
                EXECUTE migration_statement;
                DEALLOCATE PREPARE migration_statement;
            END IF;
        END
        """;

    private const string AddPrimaryKeyProcedure = """
        CREATE PROCEDURE `POMELO_AFTER_ADD_PRIMARY_KEY`(IN schema_name_arg VARCHAR(255), IN table_name_arg VARCHAR(255), IN column_name_arg VARCHAR(255))
        BEGIN
            DECLARE column_type_value VARCHAR(255);
            DECLARE column_comment_value TEXT;
            DECLARE column_extra_value VARCHAR(255);
            SELECT COLUMN_TYPE, COLUMN_COMMENT, EXTRA INTO column_type_value, column_comment_value, column_extra_value FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = IFNULL(schema_name_arg, DATABASE()) AND TABLE_NAME = table_name_arg
              AND COLUMN_NAME = column_name_arg AND COLUMN_TYPE LIKE '%int%' AND COLUMN_KEY = 'PRI' LIMIT 1;
            IF column_type_value IS NOT NULL AND JSON_CONTAINS(@larasharp_identity_columns,
                JSON_ARRAY(JSON_ARRAY(IFNULL(schema_name_arg, DATABASE()), table_name_arg, column_name_arg))) THEN
                SET @migration_sql = CONCAT('ALTER TABLE `', REPLACE(IFNULL(schema_name_arg, DATABASE()), '`', '``'), '`.`',
                    REPLACE(table_name_arg, '`', '``'), '` MODIFY COLUMN `', REPLACE(column_name_arg, '`', '``'), '` ', column_type_value,
                    ' NOT NULL AUTO_INCREMENT', IF(column_extra_value LIKE '%INVISIBLE%', ' INVISIBLE', ''), ' COMMENT ', QUOTE(column_comment_value));
                PREPARE migration_statement FROM @migration_sql;
                EXECUTE migration_statement;
                DEALLOCATE PREPARE migration_statement;
            END IF;
        END
        """;
}

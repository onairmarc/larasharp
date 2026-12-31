using System.Data.Common;
using System.Runtime.ExceptionServices;
using LaraSharp.Database.Schemas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;

namespace LaraSharp.Database.Migrations;

public sealed class MySqlDatabaseProvider(ILogger<MySqlDatabaseProvider> logger) : IDatabaseProvider
{
    public MySqlDatabaseProvider() : this(NullLogger<MySqlDatabaseProvider>.Instance)
    {
    }

    public string EfProviderName
        => "Pomelo.EntityFrameworkCore.MySql";

    public async Task<bool> HistoryExistsAsync(DbContext context, CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(context, """
                                                         SELECT COUNT(*) FROM information_schema.tables
                                                         WHERE table_schema = DATABASE() AND table_name = 'migrations'
                                                         """);

        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken)) != 0;
    }

    public async Task EnsureHistoryTableAsync(DbContext context, IReadOnlyList<MigrationOperation> operations, CancellationToken cancellationToken)
    {
        try
        {
            await ExecuteAsync(context, operations, cancellationToken);
        }
        catch (MySqlException error) when (error.Number == 1050)
        {
            logger.LogWarning("[LaraSharp] The migration history table already exists.");
        }
    }

    public async Task PreflightAsync(
        DbContext context, IReadOnlyList<(string Name, Migration Migration)> migrations, bool up, CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(context, """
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

        foreach (var (name, migration) in migrations)
        {
            var operations = GetOperations(name, migration, up);

            foreach (var operation in operations)
            {
                var procedureName = operation switch
                {
                    DropPrimaryKeyOperation => "POMELO_BEFORE_DROP_PRIMARY_KEY",
                    AddPrimaryKeyOperation => "POMELO_AFTER_ADD_PRIMARY_KEY",
                    _ => null
                };

                if (procedureName is not null && collisions.Contains(procedureName))
                {
                    throw new InvalidOperationException(
                        $"Migration '{name}' {(up ? "Up" : "Down")} cannot run: procedure '{procedureName}' already exists. Rename or remove it before retrying.");
                }
            }
        }
    }

    private IReadOnlyList<MigrationOperation> GetOperations(string name, Migration migration, bool up)
    {
        try
        {
            migration.ActiveProvider = EfProviderName;

            return up ? migration.UpOperations : migration.DownOperations;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (NotSupportedException error)
        {
            throw new NotSupportedException($"Migration '{name}' {(up ? "Up" : "Down")} failed.", error);
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"Migration '{name}' {(up ? "Up" : "Down")} failed.", error);
        }
    }

    public async Task ExecuteAsync(DbContext context, IReadOnlyList<MigrationOperation> operations, CancellationToken cancellationToken)
    {
        TranslateIdentity(operations);
        var dropKey = operations.Any(operation => operation is DropPrimaryKeyOperation);
        var addKey = operations.Any(operation => operation is AddPrimaryKeyOperation);
        var commands = context.GetService<IMigrationsSqlGenerator>().Generate(
            dropKey ? AddIdentityTrackingOperations(context, operations) : operations);
        var createdDropKey = false;
        var createdAddKey = false;
        Exception? failure = null;

        try
        {
            if (dropKey || addKey)
            {
                await ExecuteSqlAsync(context, "SET @larasharp_identity_columns = JSON_ARRAY()", cancellationToken);
            }

            if (dropKey)
            {
                await ExecuteSqlAsync(context, DropPrimaryKeyProcedure, cancellationToken);
                createdDropKey = true;
            }

            if (addKey)
            {
                await ExecuteSqlAsync(context, AddPrimaryKeyProcedure, cancellationToken);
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
                await ExecuteSqlAsync(context, $"DROP PROCEDURE IF EXISTS `{procedure.Name}`", CancellationToken.None);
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

    private static IReadOnlyList<MigrationOperation> AddIdentityTrackingOperations(DbContext context, IReadOnlyList<MigrationOperation> operations)
    {
        var strings = context.GetService<IRelationalTypeMappingSource>().GetMapping(typeof(string));

        string Literal(string? value)
            => value is null ? "NULL" : strings.GenerateSqlLiteral(value);

        var result = new List<MigrationOperation>();

        foreach (var operation in operations)
        {
            result.Add(operation);
            string? sql = operation switch
            {
                RenameColumnOperation column => $"""
                                                 SET @larasharp_identity_columns = (
                                                     SELECT COALESCE(JSON_ARRAYAGG(JSON_ARRAY(schema_name, table_name,
                                                         IF(schema_name = COALESCE({Literal(column.Schema)}, DATABASE()) AND table_name = {Literal(column.Table)}
                                                            AND column_name = {Literal(column.Name)}, {Literal(column.NewName)}, column_name))), JSON_ARRAY())
                                                     FROM JSON_TABLE(@larasharp_identity_columns, '$[*]' COLUMNS(
                                                         schema_name VARCHAR(255) PATH '$[0]', table_name VARCHAR(255) PATH '$[1]',
                                                         column_name VARCHAR(255) PATH '$[2]')) AS identities)
                                                 """,
                RenameTableOperation table => $"""
                                               SET @larasharp_identity_columns = (
                                                   SELECT COALESCE(JSON_ARRAYAGG(JSON_ARRAY(
                                                       IF(schema_name = COALESCE({Literal(table.Schema)}, DATABASE()) AND table_name = {Literal(table.Name)},
                                                          COALESCE({Literal(table.NewSchema)}, schema_name), schema_name),
                                                       IF(schema_name = COALESCE({Literal(table.Schema)}, DATABASE()) AND table_name = {Literal(table.Name)},
                                                          COALESCE({Literal(table.NewName)}, table_name), table_name), column_name)), JSON_ARRAY())
                                                   FROM JSON_TABLE(@larasharp_identity_columns, '$[*]' COLUMNS(
                                                       schema_name VARCHAR(255) PATH '$[0]', table_name VARCHAR(255) PATH '$[1]',
                                                       column_name VARCHAR(255) PATH '$[2]')) AS identities)
                                               """,
                AddPrimaryKeyOperation key when key.Columns.Length > 1 => string.Join("\n", key.Columns.Select(column =>
                    $"CALL POMELO_AFTER_ADD_PRIMARY_KEY({Literal(key.Schema)}, {Literal(key.Table)}, {Literal(column)});")),
                _ => null
            };

            if (sql is not null)
            {
                result.Add(new SqlOperation { Sql = sql });
            }
        }

        return result;
    }

    private static void TranslateIdentity(IReadOnlyList<MigrationOperation> operations)
    {
        foreach (var table in operations.OfType<CreateTableOperation>())
        {
            foreach (var column in table.Columns)
            {
                MySqlAnnotations.TranslateIdentity(column);
            }
        }
    }

    private static async Task ExecuteSqlAsync(DbContext context, string sql, CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(context, sql);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static DbCommand CreateCommand(DbContext context, string sql)
    {
        var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();

        return command;
    }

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
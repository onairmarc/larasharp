using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using LaraSharp.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MySqlConnector;
using Xunit;
using Migration = LaraSharp.Database.Migrations.Migration;
using IDatabaseProvider = LaraSharp.Database.Migrations.IDatabaseProvider;

namespace LaraSharp.Tests.Database;

public class MigrationRunnerTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
{
    [Fact]
    public Task Runner_HistoryDisposalAndOperationFail_PreservesBothAndClosesConnection()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TABLE migrations (id BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY, migration LONGTEXT NOT NULL, batch INT NOT NULL)", token);
            await context.Database.ExecuteSqlRawAsync("INSERT INTO migrations (migration, batch) VALUES ('missing', 1)", token);
            var cleanup = new InvalidOperationException("history disposal failed");
            using var observer = new HistoryDisposalFailureObserver(context.Database.GetDbConnection(), cleanup);
            observer.Start();

            try
            {
                var runner = new MigrationRunner(context, new MigrationRegistry([]));
                var error = await Assert.ThrowsAsync<AggregateException>(() => runner.RollbackAsync(token));
                Assert.Equal(2, error.InnerExceptions.Count);
                Assert.Contains("missing", Assert.IsType<InvalidOperationException>(error.InnerExceptions[0]).Message);
                Assert.Same(cleanup, error.InnerExceptions[1]);
                Assert.Equal(System.Data.ConnectionState.Closed, context.Database.GetDbConnection().State);
            }
            finally
            {
                observer.Dispose();
                await observer.DisposeHistoryAsync();
            }
        });

    [Fact]
    public Task Runner_CustomExecutionStrategy_IsNotUsedForHistory()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var factoryCalls = 0;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0)), mysql =>
                    mysql.ExecutionStrategy(dependencies =>
                    {
                        factoryCalls++;

                        return new NonRetryingExecutionStrategy(dependencies);
                    })).Options;
            await using var context = new MySqlFailureContext(options);
            _ = context.Database.CreateExecutionStrategy();
            Assert.True(factoryCalls > 0);
            factoryCalls = 0;
            var runner = new MigrationRunner(context, new MigrationRegistry([new("empty", () => new EmptyMigration())]));
            Assert.Equal(1, await runner.MigrateAsync(token));
            Assert.Equal(1, await runner.RollbackAsync(token));
            Assert.Equal(0, factoryCalls);
        });

    [Fact]
    public Task Runner_ExistingHistoryAcrossPages_PreservesSignedIdsBatchesAndRollbackOrder()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            await context.Database.OpenConnectionAsync(token);
            await context.Database.ExecuteSqlRawAsync("SET SESSION sql_mode = CONCAT(@@sql_mode, ',NO_AUTO_VALUE_ON_ZERO')", token);
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TABLE migrations (id BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY, migration LONGTEXT NOT NULL, batch INT NOT NULL)", token);
            await context.Database.ExecuteSqlRawAsync("CREATE TABLE rollback_log (sequence INT NOT NULL AUTO_INCREMENT PRIMARY KEY, history_id BIGINT NOT NULL)", token);
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER record_history_delete AFTER DELETE ON migrations FOR EACH ROW INSERT INTO rollback_log (history_id) VALUES (OLD.id)", token);
            var values = string.Join(", ", Enumerable.Range(-260, 520)
                .Select(id => $"({id}, 'entry_{id}', {(id is -260 or 0 or 258 ? -2 : -4)})"));
            await using var insert = context.Database.GetDbConnection().CreateCommand();
            insert.CommandText = $"INSERT INTO migrations (id, migration, batch) VALUES {values}";
            await insert.ExecuteNonQueryAsync(token);
            Assert.Equal(3, await context.Database.SqlQueryRaw<int>("""
                                                                    SELECT COUNT(*) AS Value FROM information_schema.columns
                                                                    WHERE table_schema = DATABASE() AND table_name = 'migrations'
                                                                      AND ((column_name = 'id' AND column_type = 'bigint' AND column_key = 'PRI' AND extra = 'auto_increment' AND is_nullable = 'NO')
                                                                        OR (column_name = 'migration' AND data_type = 'longtext' AND is_nullable = 'NO')
                                                                        OR (column_name = 'batch' AND data_type = 'int' AND is_nullable = 'NO'))
                                                                    """).SingleAsync(token));
            var registrations = Enumerable.Range(-260, 520)
                .Select(id => new MigrationRegistration($"entry_{id}", () => new EmptyMigration()))
                .Append(new MigrationRegistration("ENTRY_-260", () => new EmptyMigration()));
            var runner = new MigrationRunner(context, new MigrationRegistry(registrations));

            Assert.Equal(1, await runner.MigrateAsync(token));
            Assert.Equal(-1, await context.Database.SqlQueryRaw<int>("SELECT batch AS Value FROM migrations WHERE BINARY migration = BINARY 'ENTRY_-260'").SingleAsync(token));
            Assert.Equal(1, await runner.RollbackAsync(token));
            var latestOnly = new MigrationRunner(context, new MigrationRegistry([
                new("entry_-260", () => new EmptyMigration()),
                new("entry_0", () => new EmptyMigration()),
                new("entry_258", () => new EmptyMigration())
            ]));
            Assert.Equal(3, await latestOnly.RollbackAsync(token));
            var deleted = await context.Database.SqlQueryRaw<long>("SELECT history_id AS Value FROM rollback_log ORDER BY sequence").ToArrayAsync(token);
            Assert.Equal([260L, 258L, 0L, -260L], deleted);
            Assert.Equal(517, await context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM migrations").SingleAsync(token));
        });

    [Fact]
    public Task Runner_TransactionAndTrackedChanges_LeavesOwnershipAndPendingEntitiesWithCaller()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<TrackedContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new TrackedContext(options);
            await context.Database.ExecuteSqlRawAsync("CREATE TABLE tracked_items (id INT NOT NULL PRIMARY KEY)", token);
            var empty = new MigrationRunner(context, new MigrationRegistry([]));
            Assert.Equal(0, await empty.MigrateAsync(token));
            var item = new TrackedItem { Id = 123 };
            context.Add(item);
            await context.Database.OpenConnectionAsync(token);
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            var runner = new MigrationRunner(context, new MigrationRegistry([new("empty", () => new EmptyMigration())]));

            Assert.Equal(1, await runner.MigrateAsync(token));
            Assert.Equal(EntityState.Added, context.Entry(item).State);
            Assert.Equal(0, await context.Set<TrackedItem>().AsNoTracking().CountAsync(token));
            Assert.Equal(1, await context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM migrations").SingleAsync(token));
            Assert.Same(transaction, context.Database.CurrentTransaction);
            Assert.Equal(System.Data.ConnectionState.Open, context.Database.GetDbConnection().State);
            await transaction.RollbackAsync(token);
            Assert.Equal(0, await context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM migrations").SingleAsync(token));
            Assert.Equal(EntityState.Added, context.Entry(item).State);
            Assert.Equal(System.Data.ConnectionState.Open, context.Database.GetDbConnection().State);
            await transaction.DisposeAsync();
            Assert.Equal(1, await runner.MigrateAsync(token));
            await using var rollbackTransaction = await context.Database.BeginTransactionAsync(token);
            Assert.Equal(1, await runner.RollbackAsync(token));
            Assert.Equal(0, await context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM migrations").SingleAsync(token));
            Assert.Same(rollbackTransaction, context.Database.CurrentTransaction);
            await rollbackTransaction.RollbackAsync(token);
            Assert.Equal(1, await context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM migrations").SingleAsync(token));
            Assert.Equal(System.Data.ConnectionState.Open, context.Database.GetDbConnection().State);
            Assert.Equal(EntityState.Added, context.Entry(item).State);
        });

    [Fact]
    public Task Runner_ApplyRollbackAndLateNames_UsesRecordedOrderAndOrdinalNames()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var first = new MigrationRunner(context, new MigrationRegistry([
                new("z", () => new CreateItems()),
            ]));
            Assert.Equal(0, await first.RollbackAsync(token));
            Assert.Equal(1, await first.MigrateAsync(token));
            Assert.Equal(0, await first.MigrateAsync(token));
            var next = new MigrationRunner(context, new MigrationRegistry([
                new("z", () => new CreateItems()),
                new("a", () => new RenameItems()),
                new("A", () => new EmptyMigration()),
            ]));
            Assert.Equal(2, await next.MigrateAsync(token));
            Assert.Equal(0, await next.MigrateAsync(token));
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                                  SELECT COUNT(*) FROM information_schema.columns
                                  WHERE table_schema = DATABASE() AND table_name = 'migrations'
                                    AND ((column_name = 'id' AND column_type = 'bigint' AND column_key = 'PRI' AND extra = 'auto_increment' AND is_nullable = 'NO')
                                      OR (column_name = 'migration' AND data_type = 'longtext' AND is_nullable = 'NO')
                                      OR (column_name = 'batch' AND data_type = 'int' AND is_nullable = 'NO'))
                                  """;
            Assert.Equal(3L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = "SELECT COUNT(*) FROM migrations WHERE BINARY migration IN (BINARY 'A', BINARY 'a')";
            Assert.Equal(2L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            Assert.Equal(2, await next.RollbackAsync(token));
            Assert.Equal(1, await next.RollbackAsync(token));
            Assert.Equal(0, await next.RollbackAsync(token));
            Assert.Equal(1, await first.MigrateAsync(token));
            Assert.Equal(2, await next.MigrateAsync(token));
        });

    [Fact]
    public Task Runner_MissingRegistration_PreflightsBatch()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var all = new MigrationRunner(context, new MigrationRegistry([
                new("a", () => new CreateItems()),
                new("b", () => new RenameItems()),
            ]));
            Assert.Equal(2, await all.MigrateAsync(token));
            var partial = new MigrationRunner(context, new MigrationRegistry([new("b", () => new RenameItems())]));
            Assert.Contains("a", (await Assert.ThrowsAsync<InvalidOperationException>(() => partial.RollbackAsync(token))).Message);
            Assert.Equal(2, await all.RollbackAsync(token));
        });

    [Fact]
    public Task Runner_ProviderFailure_PreservesEarlierHistoryAndPartialDdl()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var runner = new MigrationRunner(context, new MigrationRegistry([
                new("a", () => new CreateItems()),
                new("b", () => new FailureMigration()),
            ]));
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
            Assert.Contains("b", error.Message);
            Assert.Contains("Up", error.Message);
            Assert.IsType<MySqlException>(error.InnerException);
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM migrations";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'partial'";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        });

    [Fact]
    public Task Runner_SchemaOperations_ExecuteAndReverseOnMySql()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var runner = new MigrationRunner(context, new MigrationRegistry([
                new("a", () => new MySqlSchemaMigration()),
                new("b", () => new ChangeSchema())
            ]));
            Assert.Equal(2, await runner.MigrateAsync(token));
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                                  SELECT COUNT(*) FROM information_schema.statistics
                                  WHERE table_schema = DATABASE() AND table_name = 'renamed_widgets' AND index_name = 'AK_widgets_quantity' AND non_unique = 0
                                  """;
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            Assert.Equal(2, await runner.RollbackAsync(token));
            Assert.Equal(2, await runner.MigrateAsync(token));
        });

    [Fact]
    public Task Runner_ExplicitColumnAnnotation_CreatesMySqlIdentityColumn()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var runner = new MigrationRunner(context, new MigrationRegistry([new("annotated", () => new AnnotatedColumnMigration())]));
            Assert.Equal(1, await runner.MigrateAsync(token));
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT extra FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'annotated' AND column_name = 'sequence'";
            Assert.Equal("auto_increment", await command.ExecuteScalarAsync(token));
            command.CommandText = "INSERT INTO annotated () VALUES (), ()";
            await command.ExecuteNonQueryAsync(token);
            command.CommandText = "SELECT COUNT(DISTINCT sequence) FROM annotated WHERE sequence > 0";
            Assert.Equal(2L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            Assert.Equal(1, await runner.RollbackAsync(token));
            command.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'annotated'";
            Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        });

    [Fact]
    public Task Runner_PrimaryKeyChanges_ExecutesProviderHelpers()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var runner = new MigrationRunner(context, new MigrationRegistry([
                new("a", () => new CreateItems()),
                new("b", () => new ChangePrimaryKey()),
            ]));
            Assert.Equal(2, await runner.MigrateAsync(token));
            Assert.Equal(2, await runner.RollbackAsync(token));
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Runner_PrimaryKeyChanges_PreservesGenerationAndRows(bool identity)
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            await context.Database.ExecuteSqlRawAsync(identity
                ? "CREATE TABLE items (id BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY COMMENT 'preserved')"
                : "CREATE TABLE items (id BIGINT NOT NULL PRIMARY KEY COMMENT 'preserved')", token);
            await context.Database.ExecuteSqlRawAsync("INSERT INTO items (id) VALUES (42)", token);
            var runner = new MigrationRunner(context, new MigrationRegistry([new("key", () => new ChangePrimaryKey())]));
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();

            Assert.Equal(1, await runner.MigrateAsync(token));

            for (var pass = 0; pass < 2; pass++)
            {
                command.CommandText = "SELECT extra FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'items' AND column_name = 'id'";
                Assert.Equal(identity ? "auto_increment" : "", await command.ExecuteScalarAsync(token));
                command.CommandText = "SELECT COUNT(*) FROM items WHERE id = 42";
                Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
                command.CommandText = "SELECT column_comment FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'items' AND column_name = 'id'";
                Assert.Equal("preserved", await command.ExecuteScalarAsync(token));

                if (identity)
                {
                    command.CommandText = "INSERT INTO items () VALUES ()";
                    await command.ExecuteNonQueryAsync(token);
                    Assert.True(command.LastInsertedId > 42);
                }

                if (pass == 0)
                {
                    Assert.Equal(1, await runner.RollbackAsync(token));
                }
            }
        });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public Task Runner_CompositeKeyAfterRenames_PreservesIdentity(bool identity, bool rename)
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            await context.Database.ExecuteSqlRawAsync(identity
                ? "CREATE TABLE items (id BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY, other INT NOT NULL)"
                : "CREATE TABLE items (id BIGINT NOT NULL PRIMARY KEY, other INT NOT NULL)", token);
            await context.Database.ExecuteSqlRawAsync("INSERT INTO items (id, other) VALUES (42, 1)", token);
            var runner = new MigrationRunner(context, new MigrationRegistry([new("key", () => new CompositeKeyMigration(rename))]));
            Assert.Equal(1, await runner.MigrateAsync(token));
            var table = rename ? "renamed_items" : "items";
            var column = rename ? "renamed_id" : "id";
            var extra = await context.Database.SqlQuery<string>(
                    $"SELECT extra AS Value FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = {table} AND column_name = {column}")
                .SingleAsync(token);
            Assert.Equal(identity ? "auto_increment" : "", extra);

            if (identity)
            {
                await context.Database.ExecuteSqlRawAsync(rename
                    ? "INSERT INTO renamed_items (other) VALUES (2)" : "INSERT INTO items (other) VALUES (2)", token);
                Assert.True(await context.Database.SqlQueryRaw<long>(rename
                    ? "SELECT MAX(renamed_id) AS Value FROM renamed_items" : "SELECT MAX(id) AS Value FROM items").SingleAsync(token) > 42);
            }

            Assert.Equal(1, await runner.RollbackAsync(token));
            extra = await context.Database.SqlQueryRaw<string>(
                    "SELECT extra AS Value FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'items' AND column_name = 'id'")
                .SingleAsync(token);
            Assert.Equal(identity ? "auto_increment" : "", extra);
        });

    [Fact]
    public Task Runner_PrimaryKeyChanges_PreservesInvisibleIdentity()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TABLE items (id BIGINT NOT NULL AUTO_INCREMENT INVISIBLE PRIMARY KEY COMMENT 'preserved', value INT NOT NULL DEFAULT 0)", token);
            await context.Database.ExecuteSqlRawAsync("INSERT INTO items (id) VALUES (42)", token);
            var runner = new MigrationRunner(context, new MigrationRegistry([new("key", () => new ChangePrimaryKey())]));
            Assert.Equal(1, await runner.MigrateAsync(token));

            for (var pass = 0; pass < 2; pass++)
            {
                var extra = await context.Database.SqlQueryRaw<string>(
                        "SELECT extra AS Value FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'items' AND column_name = 'id'")
                    .SingleAsync(token);
                Assert.Contains("auto_increment", extra);
                Assert.Contains("INVISIBLE", extra);
                Assert.Equal(1, await context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM items WHERE id = 42").SingleAsync(token));
                await context.Database.ExecuteSqlRawAsync("INSERT INTO items (value) VALUES (1)", token);
                Assert.True(await context.Database.SqlQueryRaw<long>("SELECT MAX(id) AS Value FROM items").SingleAsync(token) > 42);

                if (pass == 0)
                {
                    Assert.Equal(1, await runner.RollbackAsync(token));
                }
            }
        });

    [Theory]
    [InlineData("POMELO_BEFORE_DROP_PRIMARY_KEY")]
    [InlineData("POMELO_AFTER_ADD_PRIMARY_KEY")]
    public Task Runner_ExistingProviderProcedure_IsPreservedBeforeDatabaseChanges(string procedure)
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            await context.Database.ExecuteSqlRawAsync(procedure == "POMELO_BEFORE_DROP_PRIMARY_KEY"
                ? "CREATE PROCEDURE `POMELO_BEFORE_DROP_PRIMARY_KEY`() SELECT 123"
                : "CREATE PROCEDURE `POMELO_AFTER_ADD_PRIMARY_KEY`() SELECT 123", token);
            var runner = new MigrationRunner(context, new MigrationRegistry([new("key", () => new ChangePrimaryKey())]));
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
            Assert.Contains(procedure, error.ToString());
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = $"CALL `{procedure}`()";
            Assert.Equal(123, Convert.ToInt32(await command.ExecuteScalarAsync(token)));
            command.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'migrations'";
            Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        });

    [Fact]
    public Task Runner_ExistingProcedure_OnlyBlocksMigrationsThatNeedIt()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            await context.Database.ExecuteSqlRawAsync("CREATE PROCEDURE `POMELO_BEFORE_DROP_PRIMARY_KEY`() SELECT 123", token);
            var runner = new MigrationRunner(context, new MigrationRegistry([new("empty", () => new EmptyMigration())]));
            Assert.Equal(0, await runner.RollbackAsync(token));
            Assert.Equal(1, await runner.MigrateAsync(token));
            Assert.Equal(0, await runner.MigrateAsync(token));
            Assert.Equal(1, await runner.RollbackAsync(token));
        });

    [Fact]
    public Task Runner_ExistingProcedure_BlocksRollbackBeforeChangingHistoryOrSchema()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            await context.Database.ExecuteSqlRawAsync("CREATE TABLE items (id BIGINT NOT NULL PRIMARY KEY)", token);
            var runner = new MigrationRunner(context, new MigrationRegistry([new("key", () => new ChangePrimaryKey())]));
            Assert.Equal(1, await runner.MigrateAsync(token));
            await context.Database.ExecuteSqlRawAsync("CREATE PROCEDURE `POMELO_BEFORE_DROP_PRIMARY_KEY`() SELECT 123", token);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RollbackAsync(token));
            Assert.Contains("POMELO_BEFORE_DROP_PRIMARY_KEY", error.Message);
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "CALL `POMELO_BEFORE_DROP_PRIMARY_KEY`()";
            Assert.Equal(123, Convert.ToInt32(await command.ExecuteScalarAsync(token)));
            command.CommandText = "SELECT COUNT(*) FROM migrations";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText =
                "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'items' AND column_name = 'id' AND column_key = 'PRI' AND extra = ''";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        });

    [Fact]
    public Task Runner_CancellationDuringCommand_LeavesHistoryUnrecorded()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var runner = new MigrationRunner(context, new MigrationRegistry([new("slow", () => new SlowMigration())]));
            using var cancellation = new CancellationTokenSource();
            var migration = runner.MigrateAsync(cancellation.Token);
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            command.CommandText = "SELECT COUNT(*) FROM information_schema.processlist WHERE db = DATABASE() AND info = 'SELECT SLEEP(30)'";

            while (Convert.ToInt64(await command.ExecuteScalarAsync(timeout.Token)) == 0)
            {
                await Task.Delay(20, timeout.Token);
            }

            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => migration);
            command.CommandText = "SELECT COUNT(*) FROM migrations";
            Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        });

    [Fact]
    public Task Runner_NullFactoryResult_DoesNotCreateHistory()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var runner = new MigrationRunner(context, new MigrationRegistry([new("invalid", () => null!)]));

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
            Assert.Contains("invalid", error.Message);
            Assert.Contains("returned null", error.Message);
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'migrations'";
            Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        });

    [Fact]
    public Task Runner_DefaultDown_ContinuesRollingBackBatch()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var runner = new MigrationRunner(context, new MigrationRegistry([
                new("a", () => new CreateItems()),
                new("no_down", () => new NoDownMigration())
            ]));
            Assert.Equal(2, await runner.MigrateAsync(token));
            Assert.Equal(2, await runner.RollbackAsync(token));
            Assert.Equal(0, await runner.RollbackAsync(token));
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'retained'";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'items'";
            Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = "SELECT COUNT(*) FROM migrations";
            Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        });

    [Fact]
    public Task Runner_Canceled_PropagatesCancellation()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var runner = new MigrationRunner(context, new MigrationRegistry([]));
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.MigrateAsync(cancellation.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RollbackAsync(cancellation.Token));
        });

    [Fact]
    public Task Runner_FreshFactoryInstance_ReceivesActiveProviderForBothDirections()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var instances = new List<ProviderMigration>();
            var runner = new MigrationRunner(context, new MigrationRegistry([
                new("provider", () =>
                {
                    var instance = new ProviderMigration();
                    instances.Add(instance);

                    return instance;
                }),
            ]));
            Assert.Equal(1, await runner.MigrateAsync(token));
            Assert.Equal(1, await runner.RollbackAsync(token));
            Assert.Equal(2, instances.Count);
            Assert.NotSame(instances[0], instances[1]);
            Assert.All(instances, instance => Assert.Equal("Pomelo.EntityFrameworkCore.MySql", instance.Provider));
        });

    [Fact]
    public Task Runner_DownFailure_PreservesFailedHistoryAndEarlierSuccess()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var runner = new MigrationRunner(context, new MigrationRegistry([
                new("a", () => new FailureDown()),
                new("b", () => new EmptyMigration()),
            ]));
            Assert.Equal(2, await runner.MigrateAsync(token));
            var error = await Assert.ThrowsAsync<NotSupportedException>(() => runner.RollbackAsync(token));
            Assert.Contains("Down", error.Message);
            Assert.Equal(1, await runner.MigrateAsync(token));
        });

    [Fact]
    public Task Runner_HistoryWriteFailure_ReportsMigrationAndRetainsDdl()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var empty = new MigrationRunner(context, new MigrationRegistry([]));
            Assert.Equal(0, await empty.MigrateAsync(token));
            await context.Database.ExecuteSqlRawAsync("""
                                                      CREATE TRIGGER reject_migration BEFORE INSERT ON migrations FOR EACH ROW
                                                      SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'history rejected'
                                                      """, token);
            var runner = new MigrationRunner(context, new MigrationRegistry([new("create", () => new CreateItems())]));
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
            Assert.Contains("create", error.Message);
            Assert.Contains("Up", error.Message);
            Assert.IsType<MySqlException>(error.InnerException);
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'items'";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = "SELECT COUNT(*) FROM migrations";
            Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        });

    [Fact]
    public Task Runner_ConnectionLostDuringMigration_PreservesOperationAndCleanupFailures()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var runner = new MigrationRunner(context, new MigrationRegistry([
                new("a", () => new CreateItems()),
                new("b", () => new DisconnectMigration()),
            ]));
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
            Assert.Contains("b", error.Message);
            var failures = Assert.IsType<AggregateException>(error.InnerException);
            Assert.Equal(2, failures.InnerExceptions.Count);
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM migrations";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        });

    [Fact]
    public Task Runner_LateNamesInSameBatch_RollsBackInRecordedOrder()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var first = new MigrationRunner(context, new MigrationRegistry([new("z", () => new CreateItems())]));
            Assert.Equal(1, await first.MigrateAsync(token));
            var late = new MigrationRunner(context, new MigrationRegistry([
                new("z", () => new CreateItems()),
                new("a", () => new RenameItems()),
            ]));
            Assert.Equal(1, await late.MigrateAsync(token));
            await context.Database.ExecuteSqlRawAsync("UPDATE migrations SET batch = 1", token);
            Assert.Equal(2, await late.RollbackAsync(token));
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Runner_UnavailableDatabase_PropagatesConnectionFailure(bool up)
    {
        var connection = new MySqlConnectionStringBuilder(server.ConnectionString)
        {
            Database = $"missing_{Guid.NewGuid():N}",
            Pooling = false
        };
        var options = new DbContextOptionsBuilder<MySqlFailureContext>()
            .UseMySql(connection.ConnectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
        await using var context = new MySqlFailureContext(options);
        var runner = new MigrationRunner(context, new MigrationRegistry([]));
        var token = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<MySqlException>(() => up ? runner.MigrateAsync(token) : runner.RollbackAsync(token));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Runner_UnsupportedProvider_FailsBeforeDatabaseWork(bool up)
    {
        var options = new DbContextOptionsBuilder<MySqlFailureContext>().UseSqlite("Data Source=/nonexistent/path/database.sqlite").Options;
        await using var context = new MySqlFailureContext(options);
        var runner = new MigrationRunner(context, new MigrationRegistry([]));
        var token = TestContext.Current.CancellationToken;
        var error = await Assert.ThrowsAsync<NotSupportedException>(() => up ? runner.MigrateAsync(token) : runner.RollbackAsync(token));
        Assert.Contains("Microsoft.EntityFrameworkCore.Sqlite", error.Message);
    }

    [Fact]
    public async Task Runner_WithDatabase_IsScopedAndDoesNotOpenConnectionOnBuild()
    {
        var builder = Application.Configure([]).WithDatabase<MySqlFailureContext>(options => options.UseSqlite("Data Source=:memory:"));
        await using var app = await builder.BuildAsync();
        await using var first = app.NativeApp.Services.CreateAsyncScope();
        await using var second = app.NativeApp.Services.CreateAsyncScope();
        Assert.Same(first.ServiceProvider.GetRequiredService<MigrationRunner>(), first.ServiceProvider.GetRequiredService<MigrationRunner>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<MigrationRunner>(), second.ServiceProvider.GetRequiredService<MigrationRunner>());
        Assert.Equal(System.Data.ConnectionState.Closed, first.ServiceProvider.GetRequiredService<MySqlFailureContext>().Database.GetDbConnection().State);
        Assert.IsType<MySqlDatabaseProvider>(first.ServiceProvider.GetRequiredService<IDatabaseProvider>());
        Assert.Same(first.ServiceProvider.GetRequiredService<IDatabaseProvider>(), first.ServiceProvider.GetRequiredService<IDatabaseProvider>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<IDatabaseProvider>(), second.ServiceProvider.GetRequiredService<IDatabaseProvider>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Runner_ConsumerProviderRegistration_UsesScopedProviderForRealMigrations(bool registerBefore)
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var builder = Application.Configure([]);

            if (registerBefore)
            {
                builder.NativeBuilder.Services.AddScoped<IDatabaseProvider, RecordingDatabaseProvider>();
            }

            builder.WithDatabase<MySqlFailureContext>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithMigrations(new MigrationRegistry([new("create", () => new CreateItems())]));

            if (!registerBefore)
            {
                builder.NativeBuilder.Services.Replace(ServiceDescriptor.Scoped<IDatabaseProvider, RecordingDatabaseProvider>());
            }

            await using var app = await builder.BuildAsync();
            await using var scope = app.NativeApp.Services.CreateAsyncScope();
            var provider = Assert.IsType<RecordingDatabaseProvider>(scope.ServiceProvider.GetRequiredService<IDatabaseProvider>());
            var runner = scope.ServiceProvider.GetRequiredService<MigrationRunner>();
            Assert.Equal(1, await runner.MigrateAsync(token));
            Assert.Equal(["exists", "preflight up", "history", "execute"], provider.Calls);
            Assert.Equal(["migrations", "items"], provider.IdentityTables);
            var context = scope.ServiceProvider.GetRequiredService<MySqlFailureContext>();
            await context.Database.ExecuteSqlRawAsync("INSERT INTO items () VALUES (), ()", token);
            Assert.Equal(2, await context.Database.SqlQueryRaw<int>("SELECT COUNT(DISTINCT id) AS Value FROM items WHERE id > 0").SingleAsync(token));
            Assert.Equal(1, await runner.RollbackAsync(token));
            Assert.Equal(["exists", "preflight up", "history", "execute", "exists", "preflight down", "execute"], provider.Calls);
        });

    [Fact]
    public Task Runner_ExplicitProvider_ExecutesRealMigration()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            var provider = new RecordingDatabaseProvider();
            var runner = new MigrationRunner(context, new MigrationRegistry([new("create", () => new CreateItems())]), provider);
            Assert.Equal(1, await runner.MigrateAsync(TestContext.Current.CancellationToken));
            Assert.Equal(["exists", "preflight up", "history", "execute"], provider.Calls);
        });

    [Fact]
    public Task MySqlProvider_DuplicateHistoryTable_LogsOnceAndOtherErrorsPropagate()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            await context.Database.OpenConnectionAsync(token);
            var logger = new RecordingMigrationLogger();
            var provider = new MySqlDatabaseProvider(logger);
            var builder = new MigrationBuilder(provider.EfProviderName);
            new Schema(builder).Create("migrations", table => table.Id());
            await provider.EnsureHistoryTableAsync(context, builder.Operations, token);
            await provider.EnsureHistoryTableAsync(context, builder.Operations, token);
            var warning = Assert.Single(logger.Events);
            Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Warning, warning.Level);
            Assert.StartsWith("[LaraSharp]", warning.Message);
            Assert.DoesNotContain(connectionString, warning.Message);
            var invalid = new MigrationBuilder(provider.EfProviderName);
            invalid.Sql("INSERT INTO missing_table VALUES (1)");
            await Assert.ThrowsAsync<MySqlException>(() => provider.EnsureHistoryTableAsync(context, invalid.Operations, token));
            Assert.Single(logger.Events);
        });

    [Fact]
    public Task MySqlProvider_IdentityMarker_TranslatesWithoutChangingNativeAnnotations()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<MySqlFailureContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new MySqlFailureContext(options);
            await context.Database.OpenConnectionAsync(token);
            var builder = new MigrationBuilder("consumer");
            new Schema(builder).Create("generated", table =>
            {
                table.Id();
                table.Long("other");
            });
            new Schema(builder).Create("authored", table => table.Id().Annotation("MySql:ValueGenerationStrategy", 0));
            var generated = Assert.IsType<CreateTableOperation>(builder.Operations[0]);
            var authored = Assert.IsType<CreateTableOperation>(builder.Operations[1]);
            Assert.Null(generated.Columns[0].FindAnnotation("MySql:ValueGenerationStrategy"));
            await new MySqlDatabaseProvider().ExecuteAsync(context, builder.Operations, token);
            Assert.Equal(1, generated.Columns[0]["MySql:ValueGenerationStrategy"]);
            Assert.Null(generated.Columns[1].FindAnnotation("MySql:ValueGenerationStrategy"));
            Assert.Equal(0, authored.Columns[0]["MySql:ValueGenerationStrategy"]);
            await context.Database.ExecuteSqlRawAsync("INSERT INTO `generated` (other) VALUES (1), (2)", token);
            Assert.Equal(2, await context.Database.SqlQueryRaw<int>("SELECT COUNT(DISTINCT id) AS Value FROM `generated` WHERE id > 0").SingleAsync(token));
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Runner_ProviderMismatch_DoesNotOpenConnectionOrInvokeFactory(bool up)
    {
        var options = new DbContextOptionsBuilder<MySqlFailureContext>().UseSqlite("Data Source=/nonexistent/path/database.sqlite").Options;
        await using var context = new MySqlFailureContext(options);
        var factoryCalls = 0;
        var provider = new RecordingDatabaseProvider();
        var runner = new MigrationRunner(context, new MigrationRegistry([
            new("create", () =>
            {
                factoryCalls++;

                return new CreateItems();
            })
        ]), provider);
        var token = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<NotSupportedException>(() => up ? runner.MigrateAsync(token) : runner.RollbackAsync(token));
        Assert.Equal(0, factoryCalls);
        Assert.Empty(provider.Calls);
        Assert.Equal(System.Data.ConnectionState.Closed, context.Database.GetDbConnection().State);
    }

    public sealed class TrackedContext(DbContextOptions<TrackedContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TrackedItem>().ToTable("tracked_items");
            modelBuilder.Entity<TrackedItem>().Property(item => item.Id).HasColumnName("id").ValueGeneratedNever();
        }
    }

    public sealed class TrackedItem
    {
        public int Id { get; set; }
    }

    public sealed class CreateItems : Migration
    {
        protected override void Up(Schema schema)
            => schema.Create("items", table => table.Id());
        public override void Down(Schema schema)
            => schema.Drop("items");
    }

    public sealed class AnnotatedColumnMigration : Migration
    {
        protected override void Up(Schema schema)
            => schema.Create("annotated", table =>
            {
                table.Long("sequence").Annotation("MySql:ValueGenerationStrategy", 1);
                table.NativeOperation.PrimaryKey = new AddPrimaryKeyOperation { Name = "PK_annotated", Table = "annotated", Columns = ["sequence"] };
            });

        public override void Down(Schema schema)
            => schema.Drop("annotated");
    }

    public sealed class RenameItems : Migration
    {
        protected override void Up(Schema schema)
            => schema.Rename("items", "renamed");
        public override void Down(Schema schema)
            => schema.Rename("renamed", "items");
    }

    public sealed class EmptyMigration : Migration
    {
        protected override void Up(Schema schema)
        {
        }
        public override void Down(Schema schema)
        {
        }
    }

    public sealed class FailureMigration : Migration
    {
        protected override void Up(Schema schema)
        {
            schema.Create("partial", table => table.Id());
            schema.NativeBuilder.Sql("INSERT INTO missing_table VALUES (1)");
        }
    }

    public sealed class FailureDown : Migration
    {
        protected override void Up(Schema schema)
        {
        }
        public override void Down(Schema schema)
            => throw new NotSupportedException("Rollback is unavailable.");
    }

    public sealed class NoDownMigration : Migration
    {
        protected override void Up(Schema schema)
            => schema.Create("retained", table => table.Id());
    }

    public sealed class ProviderMigration : Migration
    {
        public string? Provider { get; private set; }
        protected override void Up(Schema schema)
            => Provider = schema.NativeBuilder.ActiveProvider;
        public override void Down(Schema schema)
            => Provider = schema.NativeBuilder.ActiveProvider;
    }

    public sealed class DisconnectMigration : Migration
    {
        protected override void Up(Schema schema)
        {
            schema.Table("items", table => table.DropPrimaryKey("PK_items"));
            schema.NativeBuilder.Sql("KILL CONNECTION_ID()");
        }
    }

    public sealed class CompositeKeyMigration(bool rename) : Migration
    {
        protected override void Up(Schema schema)
        {
            schema.Table("items", table => table.DropPrimaryKey("PK_items"));

            if (rename)
            {
                schema.Table("items", table => table.RenameColumn("id", "renamed_id"));
                schema.Rename("items", "renamed_items");
            }

            schema.Table(rename ? "renamed_items" : "items",
                table => table.PrimaryKey("PK_items", [rename ? "renamed_id" : "id", "other"]));
        }

        public override void Down(Schema schema)
        {
            schema.Table(rename ? "renamed_items" : "items", table => table.DropPrimaryKey("PK_items"));

            if (rename)
            {
                schema.Rename("renamed_items", "items");
                schema.Table("items", table => table.RenameColumn("renamed_id", "id"));
            }

            schema.Table("items", table => table.PrimaryKey("PK_items", ["id"]));
        }
    }

    public sealed class ChangePrimaryKey : Migration
    {
        protected override void Up(Schema schema)
        {
            schema.Table("items", table =>
            {
                table.DropPrimaryKey("PK_items");
                table.PrimaryKey("PK_items", ["id"]);
            });
        }

        public override void Down(Schema schema)
            => Up(schema);
    }

    public sealed class SlowMigration : Migration
    {
        protected override void Up(Schema schema)
            => schema.NativeBuilder.Sql("SELECT SLEEP(30)");
    }

    public sealed class ChangeSchema : Migration
    {
        protected override void Up(Schema schema)
        {
            schema.Table("widgets", table =>
            {
                table.RenameColumn("other", "renamed_other");
                table.DropIndex("IX_widgets_quantity");
                table.UniqueConstraint("AK_widgets_quantity", ["quantity"]);
            });
            schema.Rename("widgets", "renamed_widgets");
        }

        public override void Down(Schema schema)
        {
            schema.Rename("renamed_widgets", "widgets");
            schema.Table("widgets", table =>
            {
                table.DropUniqueConstraint("AK_widgets_quantity");
                table.Index("IX_widgets_quantity", ["quantity"]);
                table.RenameColumn("renamed_other", "other");
            });
        }
    }
}

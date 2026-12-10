using FluentMigrator.Expressions;
using FluentMigrator.Runner.Generators.SQLite;
using Laravel.Database;

namespace Laravel.Tests.TestSupport;

internal sealed class FailingDataGenerator(Exception failure) : SQLiteGenerator
{
    public override string Generate(InsertDataExpression expression) =>
        expression.TableName == "generator_target" ? throw failure : base.Generate(expression);
}

internal sealed record DataFailureCallbacks(Exception OperationError, Exception CleanupError, Action OnOperation, Action OnCleanup);

[MigrationVersion(20261210009, "data-generator-failure")]
internal sealed class GeneratorFailureMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.Execute.Sql("CREATE TABLE generator_target (id INTEGER)");
        operations.Insert.IntoTable("generator_target").Row(new { id = 1 });
    }

    public override void Down(MigrationOperations operations) => operations.Delete.Table("generator_target");
}

[MigrationVersion(20261210010, "data-operation-cleanup-failure")]
internal sealed class DataOperationCleanupFailureMigration(DataFailureCallbacks callbacks) : Migration, IDisposable
{
    public override void Up(MigrationOperations operations)
    {
        operations.Execute.Sql("CREATE TABLE callback_partial (id INTEGER)");
        operations.Execute.WithConnection((_, _) =>
        {
            callbacks.OnOperation();
            throw callbacks.OperationError;
        });
    }

    public override void Down(MigrationOperations operations) => operations.Delete.Table("callback_partial");

    public void Dispose()
    {
        callbacks.OnCleanup();
        throw callbacks.CleanupError;
    }
}

internal sealed class DataFailureLease : IMigrationLockProvider, IMigrationLockLease
{
    public bool Held { get; private set; }

    public CancellationToken Lost => CancellationToken.None;

    public ValueTask<IMigrationLockLease> AcquireAsync(string resourceKey, TimeSpan leaseDuration, CancellationToken cancellationToken)
    {
        Held = true;
        return ValueTask.FromResult<IMigrationLockLease>(this);
    }

    public ValueTask DisposeAsync()
    {
        Held = false;
        return ValueTask.CompletedTask;
    }
}

[MigrationVersion(20261210011, "data-secret-failure")]
internal sealed class SecretCallbackFailureMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.Execute.Sql("CREATE TABLE private_sql_marker (id INTEGER)");
        operations.Execute.WithConnection((_, _) => throw new InvalidOperationException("exception_secret_marker"));
    }

    public override void Down(MigrationOperations operations) => operations.Delete.Table("private_sql_marker");
}

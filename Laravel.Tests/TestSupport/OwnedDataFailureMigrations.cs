using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261210002, "data-failure-transaction")]
public sealed class TransactionalDataFailureMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.Execute.Sql("CREATE TABLE data_partial (id INTEGER)");
        operations.Execute.Sql("INSERT INTO missing_data_table VALUES (1)");
    }

    public override void Down(MigrationOperations operations) => operations.Delete.Table("data_partial");
}

[MigrationVersion(20261210003, "data-failure-no-transaction", TransactionBehavior = MigrationTransactionBehavior.None)]
public sealed class NontransactionalDataFailureMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.Execute.Sql("CREATE TABLE data_partial (id INTEGER)");
        operations.Execute.Sql("INSERT INTO missing_data_table VALUES (1)");
    }

    public override void Down(MigrationOperations operations) => operations.Delete.Table("data_partial");
}

[MigrationVersion(20261210004, "data-callback-failure")]
public sealed class CallbackFailureMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.Execute.Sql("CREATE TABLE data_partial (id INTEGER)");
        operations.Execute.WithConnection((_, _) => throw new InvalidOperationException("callback failed"));
    }

    public override void Down(MigrationOperations operations) => operations.Delete.Table("data_partial");
}

[MigrationVersion(20261210005, "data-missing-script")]
public sealed class MissingScriptMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.Execute.Script("file-that-does-not-exist.sql");

    public override void Down(MigrationOperations operations) { }
}

[MigrationVersion(20261210006, "data-missing-resource")]
public sealed class MissingResourceMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.Execute.EmbeddedScript("missing-resource.sql");

    public override void Down(MigrationOperations operations) { }
}

[MigrationVersion(20261210007, "data-ambiguous-resource")]
public sealed class AmbiguousResourceMigration : Migration
{
    public override void Up(MigrationOperations operations) => operations.Execute.EmbeddedScript("duplicate.sql");

    public override void Down(MigrationOperations operations) { }
}

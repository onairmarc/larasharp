using Laravel.Database;

namespace Laravel.Tests.TestSupport;

[MigrationVersion(20261210001, "owned-data-operations")]
public sealed class OwnedDataOperationsMigration : Migration
{
    public override void Up(MigrationOperations operations)
    {
        operations.Execute.Sql("CREATE TABLE data_items (id INTEGER PRIMARY KEY, value TEXT)");
        if (operations.IfDatabase("sqlite").Schema.Table("data_items").Exists())
            throw new InvalidOperationException("queued SQL ran during expression collection");

        operations.Insert.IntoTable("data_items").Row(new { id = 1, value = "first" })
            .Rows(new { id = 2, value = (string?)null }, new { id = 3, value = "third" });
        operations.Insert.IntoTable("data_items").Row(new Dictionary<string, object> { ["id"] = 4, ["value"] = "fourth" });
        operations.Insert.IntoTable("data_items").Rows(
            new Dictionary<string, object> { ["id"] = 15, ["value"] = "fifteen" },
            new Dictionary<string, object> { ["id"] = 16, ["value"] = "sixteen" });
        operations.Update.Table("data_items").Set(new { value = "updated" }).Where(new { id = 1 });
        operations.Update.Table("data_items").Set(new Dictionary<string, object> { ["value"] = "dictionary" })
            .Where(new Dictionary<string, object> { ["id"] = 4 });
        operations.Delete.FromTable("data_items").IsNull("value");
        operations.Delete.FromTable("data_items").Row(new { id = 3 });
        operations.Delete.FromTable("data_items").Row(new { id = 15 }).Row(new { id = 16 });
        operations.Insert.IntoTable("data_items").Row(new { id = 18, value = (string?)null });
        operations.IfDatabase("sqlite").Insert.IntoTable("data_items").Row(new { id = 5, value = "conditional" });
        operations.IfDatabase("not-sqlite").Execute.Sql("INSERT INTO missing_table VALUES (1)");
        operations.IfDatabase(name => name.Equals("SQLite", StringComparison.OrdinalIgnoreCase))
            .Delegate(() => operations.Execute.Sql("INSERT INTO data_items VALUES (6, 'delegated')"));
        operations.IfDatabase(_ => false).Delegate(() => throw new InvalidOperationException("incorrect branch"));
        operations.Execute.WithConnection((connection, transaction) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO data_items VALUES (7, @value)";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@value";
            parameter.Value = "value'); DROP TABLE data_items; --";
            command.Parameters.Add(parameter);
            command.ExecuteNonQuery();
        }, "insert parameterized value");
        operations.IfDatabase("sqlite").Execute.EmbeddedScript("data-operations.sql");
        operations.Execute.EmbeddedScript("embedded-parameters.sql", new Dictionary<string, string> { ["id"] = "9" });
        operations.Execute.Script(Path.Combine(AppContext.BaseDirectory, "TestSupport", "script-operations.sql"),
            new Dictionary<string, string> { ["id"] = "10" });
        operations.Execute.Sql("INSERT INTO data_items VALUES ($(id), 'sql parameter')", new Dictionary<string, string> { ["id"] = "11" });
        operations.Execute.Sql("INSERT INTO data_items VALUES (12, 'description')", "insert description");
        operations.Execute.Sql("INSERT INTO data_items VALUES ($(id), 'description parameter')", "insert description with tokens",
            new Dictionary<string, string> { ["id"] = "13" });
        operations.Execute.Script(Path.Combine(AppContext.BaseDirectory, "TestSupport", "plain-script.sql"));
        operations.Execute.WithConnection((connection, transaction) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO data_items VALUES (17, 'callback')";
            command.ExecuteNonQuery();
        });
        operations.Execute.Sql("CREATE TABLE data_temporary (id INTEGER, value TEXT)");
        operations.Insert.IntoTable("data_temporary").Row(new { id = 1, value = "initial" });
        operations.Update.Table("data_temporary").Set(new { value = "all" }).AllRows();
        operations.Delete.FromTable("data_temporary").AllRows();
    }

    public override void Down(MigrationOperations operations)
    {
        operations.Delete.Table("data_temporary");
        operations.Delete.Table("data_items");
    }
}

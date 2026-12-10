using System.Data;

namespace Laravel.Database;

public interface MigrationExecute
{
    void Sql(string sqlStatement);

    void Sql(string sqlStatement, IDictionary<string, string> parameters);

    void Sql(string sqlStatement, string description);

    void Sql(string sqlStatement, string description, IDictionary<string, string> parameters);

    void Script(string pathToSqlScript);

    void Script(string pathToSqlScript, IDictionary<string, string> parameters);

    void EmbeddedScript(string embeddedSqlScriptName);

    void EmbeddedScript(string embeddedSqlScriptName, IDictionary<string, string> parameters);

    void WithConnection(Action<IDbConnection, IDbTransaction> operation);

    void WithConnection(Action<IDbConnection, IDbTransaction> operation, string description);
}

public interface MigrationIfDatabase
{
    MigrationAlter Alter { get; }

    MigrationCreate Create { get; }

    MigrationDelete Delete { get; }

    MigrationRename Rename { get; }

    MigrationInsert Insert { get; }

    MigrationExecute Execute { get; }

    MigrationSchema Schema { get; }

    MigrationUpdate Update { get; }

    void Delegate(Action delegation);
}

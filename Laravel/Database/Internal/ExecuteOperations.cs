using System.Data;
using System.Reflection;
using FluentMigrator.Builders.Execute;
using FluentMigrator.Infrastructure;

namespace Laravel.Database.Internal;

internal sealed class ExecuteOperations(IExecuteExpressionRoot root, Assembly assembly) : MigrationExecute
{
    public void Sql(string sqlStatement) => root.Sql(sqlStatement);

    public void Sql(string sqlStatement, IDictionary<string, string> parameters) => root.Sql(sqlStatement, parameters);

    public void Sql(string sqlStatement, string description) => root.Sql(sqlStatement, description);

    public void Sql(string sqlStatement, string description, IDictionary<string, string> parameters) => root.Sql(sqlStatement, description, parameters);

    public void Script(string pathToSqlScript) => root.Script(pathToSqlScript);

    public void Script(string pathToSqlScript, IDictionary<string, string> parameters) => root.Script(pathToSqlScript, parameters);

    public void EmbeddedScript(string embeddedSqlScriptName) => EmbeddedRoot().EmbeddedScript(embeddedSqlScriptName);

    public void EmbeddedScript(string embeddedSqlScriptName, IDictionary<string, string> parameters) =>
        EmbeddedRoot().EmbeddedScript(embeddedSqlScriptName, parameters);

    public void WithConnection(Action<IDbConnection, IDbTransaction> operation) => root.WithConnection(operation);

    public void WithConnection(Action<IDbConnection, IDbTransaction> operation, string description) => root.WithConnection(operation, description);

    private ExecuteExpressionRoot EmbeddedRoot()
    {
        var original = ((IMigrationContextAccessor)root).GetMigrationContext();
        var context = new MigrationContext(original.QuerySchema, new ResourceServices(original.ServiceProvider, assembly), original.Connection)
        {
            Expressions = original.Expressions
        };

        return new ExecuteExpressionRoot(context);
    }

    private sealed class ResourceServices(IServiceProvider services, Assembly assembly) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IEnumerable<IEmbeddedResourceProvider>)
                ? new IEmbeddedResourceProvider[] { new DefaultEmbeddedResourceProvider(assembly) }
                : services.GetService(serviceType);
    }
}

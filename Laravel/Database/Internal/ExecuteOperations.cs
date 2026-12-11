using System.Reflection;
using FluentMigrator.Builders.Execute;
using FluentMigrator.Infrastructure;

namespace Laravel.Database.Internal;

internal partial class ExecuteOperations
{
    private ExecuteExpressionRoot EmbeddedRoot()
    {
        var original = ((IMigrationContextAccessor)builder).GetMigrationContext();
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

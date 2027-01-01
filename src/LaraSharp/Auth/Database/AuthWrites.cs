using Microsoft.EntityFrameworkCore;

namespace LaraSharp.Auth.Database;

internal static class AuthWrites
{
    // SaveChanges also persists unrelated changes on the application's scoped context.
    internal static void RequireCleanContext(this DbContext database, string operation)
    {
        if (database.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException($"Save or discard pending database changes before {operation}.");
        }
    }

    internal static async Task InsertAuthRecordAsync<TEntity>(this DbContext database, TEntity record, string operation, CancellationToken cancellationToken)
        where TEntity : class
    {
        database.RequireCleanContext(operation);
        var entry = database.Add(record);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            entry.State = EntityState.Detached;
        }
    }
}

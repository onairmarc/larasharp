namespace Laravel.Database.Internal;

internal sealed record MigrationFailureContext(long Version, string? Origin, string? MigrationId)
{
    private static readonly object Key = new();

    public static void Attach(Exception error, MigrationFailureContext context) => error.Data[Key] = context;

    public static MigrationFailureContext? Find(Exception error)
    {
        if (error.Data[Key] is MigrationFailureContext context)
            return context;
        if (error is AggregateException aggregate)
            return aggregate.InnerExceptions.Select(Find).FirstOrDefault(item => item is not null);
        return error.InnerException is null ? null : Find(error.InnerException);
    }
}

internal sealed class MigrationFailureTracker
{
    public MigrationFailureContext? Current { get; set; }
}

namespace Laravel.Tests.TestSupport;

public sealed class TrackingAsyncDisposable(Exception? failure = null) : IAsyncDisposable
{
    public int DisposalCount { get; private set; }

    public ValueTask DisposeAsync()
    {
        DisposalCount++;
        return failure is null ? ValueTask.CompletedTask : ValueTask.FromException(failure);
    }
}

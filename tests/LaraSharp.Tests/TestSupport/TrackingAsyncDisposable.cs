namespace LaraSharp.Tests.TestSupport;

public sealed class TrackingAsyncDisposable(Exception? failure = null, Action? onDispose = null) : IAsyncDisposable
{
    public int DisposalCount { get; private set; }

    public ValueTask DisposeAsync()
    {
        DisposalCount++;
        onDispose?.Invoke();
        return failure is null ? ValueTask.CompletedTask : ValueTask.FromException(failure);
    }
}

namespace LaraSharp.Tests.TestSupport;

internal sealed class TestClock : TimeProvider
{
    private long _ticks = DateTimeOffset.UtcNow.Ticks;

    public override DateTimeOffset GetUtcNow()
        => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

    internal void Advance(TimeSpan duration)
        => Interlocked.Add(ref _ticks, duration.Ticks);
}
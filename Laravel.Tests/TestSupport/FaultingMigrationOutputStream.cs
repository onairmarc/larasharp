namespace Laravel.Tests.TestSupport;

public enum MigrationOutputFailure
{
    Write,
    Flush,
    Dispose,
    WriteAndDispose
}

internal sealed class FaultingMigrationOutputStream(Stream inner, MigrationOutputFailure failure, Exception operationError, Exception disposeError) : Stream
{
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set => throw new NotSupportedException(); }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (failure is MigrationOutputFailure.Write or MigrationOutputFailure.WriteAndDispose)
        {
            await inner.WriteAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
            throw operationError;
        }

        await inner.WriteAsync(buffer, cancellationToken);
    }

    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        if (failure == MigrationOutputFailure.Flush)
            return Task.FromException(operationError);

        return inner.FlushAsync(cancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        await inner.DisposeAsync();
        if (failure is MigrationOutputFailure.Dispose or MigrationOutputFailure.WriteAndDispose)
            throw disposeError;
    }

    public override void Flush() => inner.Flush();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

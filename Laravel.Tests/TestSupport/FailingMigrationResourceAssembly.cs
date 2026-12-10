using System.Reflection;

namespace Laravel.Tests.TestSupport;

internal sealed class FailingMigrationResourceAssembly(Exception readError, Exception disposeError) : Assembly
{
    public override Stream GetManifestResourceStream(string name) => new FailingResourceStream(readError, disposeError);

    private sealed class FailingResourceStream(Exception readError, Exception disposeError) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => throw readError;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(readError);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Task.FromException<int>(readError);

        public override ValueTask DisposeAsync() => ValueTask.FromException(disposeError);

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

internal sealed class InvalidUtf8MigrationResourceAssembly : Assembly
{
    public override Stream GetManifestResourceStream(string name) => new MemoryStream([0xff, 0xfe, 0xff]);
}

internal sealed class MultipleMigrationResourceAssembly : Assembly
{
    public override Stream? GetManifestResourceStream(string name) => name switch
    {
        "first.cs.txt" => new MemoryStream("first source"u8.ToArray()),
        "second.cs.txt" => new MemoryStream("second source"u8.ToArray()),
        _ => null
    };
}

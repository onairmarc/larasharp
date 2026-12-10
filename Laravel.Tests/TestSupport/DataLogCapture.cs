using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Laravel.Tests.TestSupport;

internal sealed class DataLogCapture : ILoggerProvider
{
    public ConcurrentQueue<DataLogEntry> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new CaptureLogger(Entries);

    public void Dispose() { }

    private sealed class CaptureLogger(ConcurrentQueue<DataLogEntry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            entries.Enqueue(new DataLogEntry(logLevel, formatter(state, exception), exception));
        }
    }
}

internal sealed record DataLogEntry(LogLevel Level, string Message, Exception? Exception);

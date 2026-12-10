using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Laravel.Tests.TestSupport;

internal sealed class MigrationLogCapture : ILoggerProvider
{
    public ConcurrentQueue<MigrationLogEntry> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(Entries);

    public void Dispose() { }

    private sealed class Logger(ConcurrentQueue<MigrationLogEntry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel) && state is IEnumerable<KeyValuePair<string, object?>> properties)
                entries.Enqueue(new MigrationLogEntry(properties.ToDictionary(pair => pair.Key, pair => pair.Value), exception));
        }
    }
}

internal sealed record MigrationLogEntry(IReadOnlyDictionary<string, object?> Properties, Exception? Exception);

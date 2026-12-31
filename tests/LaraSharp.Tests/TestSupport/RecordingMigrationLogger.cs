using LaraSharp.Database.Migrations;
using Microsoft.Extensions.Logging;

namespace LaraSharp.Tests.TestSupport;

public sealed class RecordingMigrationLogger : ILogger<MySqlDatabaseProvider>
{
    public List<(LogLevel Level, string Message)> Events { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        => null;
    public bool IsEnabled(LogLevel logLevel)
        => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Events.Add((logLevel, formatter(state, exception)));
}
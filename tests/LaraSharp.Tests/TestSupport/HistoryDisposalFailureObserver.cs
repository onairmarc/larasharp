using System.Data.Common;
using System.Diagnostics;
using LaraSharp.Database.Migrations;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LaraSharp.Tests.TestSupport;

public sealed class HistoryDisposalFailureObserver(DbConnection connection, Exception failure) :
    IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly object _gate = new();
    private readonly List<IDisposable> _events = [];
    private bool _disposed;
    private MigrationHistoryContext? _history;

    public void Start()
        => _subscription = DiagnosticListener.AllListeners.Subscribe(this);

    private IDisposable? _subscription;

    public void OnNext(DiagnosticListener listener)
    {
        if (listener.Name == "Microsoft.EntityFrameworkCore")
        {
            lock (_gate)
            {
                if (!_disposed)
                {
                    _events.Add(listener.Subscribe(this));
                }
            }
        }
    }

    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (value.Value is ContextInitializedEventData initialized
            && initialized.Context is MigrationHistoryContext history
            && ReferenceEquals(RelationalOptionsExtension.Extract(initialized.ContextOptions).Connection, connection))
        {
            Volatile.Write(ref _history, history);
        }
        else if (value.Key == CoreEventId.ContextDisposed.Name
                 && value.Value is DbContextEventData disposed
                 && ReferenceEquals(disposed.Context, Volatile.Read(ref _history)))
        {
            throw failure;
        }
    }

    public void OnError(Exception error)
    {
    }
    public void OnCompleted()
    {
    }

    public void Dispose()
    {
        _subscription?.Dispose();

        lock (_gate)
        {
            _disposed = true;

            foreach (var subscription in _events)
            {
                subscription.Dispose();
            }
        }
    }

    public async ValueTask DisposeHistoryAsync()
    {
        if (Volatile.Read(ref _history) is { } history)
        {
            await history.DisposeAsync();
        }
    }
}
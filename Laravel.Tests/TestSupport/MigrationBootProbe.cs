using Laravel.Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Laravel.Tests.TestSupport;

internal sealed class MigrationBootProbe
{
    public bool Booted { get; set; }
    public bool Executed { get; set; }
    public bool Started { get; set; }
    public bool Resolved { get; set; }
    public bool RunnerResolved { get; set; }
    public bool FailBoot { get; init; }
    public bool FailCleanup { get; init; }
}

internal sealed class MigrationBootProvider : Laravel.Foundation.ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
    }

    public override void Boot(Application app)
    {
        var probe = app.NativeApp.Services.GetRequiredService<MigrationBootProbe>();
        app.NativeApp.Services.GetRequiredService<MigrationBootCleanup>();
        probe.Booted = true;
        if (probe.FailBoot)
            throw new InvalidOperationException("boot failed");
    }
}

internal sealed class MigrationBootCleanup(MigrationBootProbe probe) : IDisposable
{
    public void Dispose()
    {
        if (probe.FailCleanup)
            throw new InvalidOperationException("cleanup failed");
    }
}

internal sealed class MigrationBootHostService(MigrationBootProbe probe, IHostApplicationLifetime lifetime) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        probe.Started = true;
        lifetime.ApplicationStarted.Register(lifetime.StopApplication);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

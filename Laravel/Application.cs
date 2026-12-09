using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using ApplicationBuilder = Laravel.Foundation.ApplicationBuilder;

namespace Laravel;

public sealed class Application : IDisposable, IAsyncDisposable
{
    internal Application(WebApplication nativeApp)
    {
        NativeApp = nativeApp;
        Routes = new Router(nativeApp);
    }

    public WebApplication NativeApp { get; }
    public Router Routes { get; }
    public ValueTask DisposeAsync() => NativeApp.DisposeAsync();
    public void Dispose() => ((IDisposable)NativeApp).Dispose();
    public static ApplicationBuilder Configure(string[] args) => new(WebApplication.CreateBuilder(args));

    public Task RunAsync(string? url = null) => NativeApp.RunAsync(url);
}

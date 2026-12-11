using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using ApplicationBuilder = Laravel.Foundation.ApplicationBuilder;

namespace Laravel;

public sealed class Application : IAsyncDisposable
{
    internal Application(WebApplication nativeApp)
    {
        NativeApp = nativeApp;
        Routes = new Router(nativeApp);
    }

    public WebApplication NativeApp { get; }
    public Router Routes { get; }
    public ValueTask DisposeAsync() => NativeApp.DisposeAsync();
    public static ApplicationBuilder Configure(string[] args) => new(WebApplication.CreateBuilder(args));
    public static CommandApplication Configure(string[] args, Action<ApplicationBuilder> configure) => new(args, configure);
    public static CommandApplication ConfigureCommands(string[] args, Action<ApplicationBuilder> configure) => Configure(args, configure);

    public Task RunAsync(string? url = null) => NativeApp.RunAsync(url);
}

using Laravel.Foundation;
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
    public static ApplicationBuilder Configure(string[] args) => Configure(new ApplicationOptions(args ?? []));
    public static ApplicationBuilder Configure(ApplicationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new(WebApplication.CreateBuilder(options.ToWebApplicationOptions()));
    }
    public static Task<int> RunAsync(string[] args, Action<ApplicationBuilder> configure) =>
        RunAsync(new ApplicationOptions(args), configure);

    public static Task<int> RunAsync(ApplicationOptions options, Action<ApplicationBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(configure);
        return new CommandDispatcher(options, configure).RunAsync();
    }

    public Task RunAsync(string? url = null) => NativeApp.RunAsync(url);
}

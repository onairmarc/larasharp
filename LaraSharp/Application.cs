using LaraSharp.Foundation;
using LaraSharp.Routing;
using Microsoft.AspNetCore.Builder;
using ApplicationBuilder = LaraSharp.Foundation.ApplicationBuilder;

namespace LaraSharp;

public sealed class Application : IAsyncDisposable
{
    internal Application(WebApplication nativeApp)
    {
        NativeApp = nativeApp;
        Routes = new Router(nativeApp);
    }

    public WebApplication NativeApp { get; }
    public Router Routes { get; }
    public ValueTask DisposeAsync()
        => NativeApp.DisposeAsync();
    public static ApplicationBuilder Configure(string[] args)
        => Configure(new ApplicationOptions(args ?? []));
    public static ApplicationBuilder Configure(ApplicationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return new ApplicationBuilder(WebApplication.CreateBuilder(options.ToWebApplicationOptions()));
    }

    public Task RunAsync(string? url = null)
        => NativeApp.RunAsync(url);
}
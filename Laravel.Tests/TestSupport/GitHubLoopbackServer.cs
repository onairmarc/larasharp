using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Laravel.Tests.TestSupport;

public sealed record GitHubRequest(string Method, string Path, string Body, string Authorization);

public sealed class GitHubLoopbackServer : IAsyncDisposable
{
    private readonly WebApplication _application;
    public ConcurrentQueue<GitHubRequest> Requests { get; } = new();
    public Uri Address { get; private set; } = null!;

    private GitHubLoopbackServer(WebApplication application) => _application = application;

    public static async Task<GitHubLoopbackServer> StartAsync(Func<HttpContext, GitHubRequest, Task> handler)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        var application = builder.Build();
        var server = new GitHubLoopbackServer(application);
        application.Run(async context =>
        {
            using var reader = new StreamReader(context.Request.Body);
            var body = await reader.ReadToEndAsync();
            var request = new GitHubRequest(context.Request.Method, context.Request.Path, body, context.Request.Headers.Authorization.ToString());
            server.Requests.Enqueue(request);
            await handler(context, request);
        });
        await application.StartAsync();
        var addresses = application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>();
        server.Address = new Uri(addresses?.Addresses.Single() ?? throw new InvalidOperationException("Missing loopback address."));
        return server;
    }

    public async ValueTask DisposeAsync() => await _application.DisposeAsync();
}

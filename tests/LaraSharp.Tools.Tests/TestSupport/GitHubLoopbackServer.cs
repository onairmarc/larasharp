using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LaraSharp.Tools.Tests.TestSupport;

public sealed record GitHubRequest(string Method, string Path, string Body, string Authorization);

public sealed class GitHubLoopbackServer : IAsyncDisposable
{
    private readonly WebApplication _application;
    public ConcurrentQueue<GitHubRequest> Requests { get; } = new();
    public Uri Address { get; private set; } = null!;

    private GitHubLoopbackServer(WebApplication application)
        => _application = application;

    public static async Task<GitHubLoopbackServer> StartAsync(
        Func<HttpContext, GitHubRequest, Task> handler, string authorAssociation = "NONE", bool handleAuthorAssociation = true)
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

            if (handleAuthorAssociation && request.Method == "POST" && request.Path.EndsWith("/graphql", StringComparison.Ordinal) &&
                request.Body.Contains("authorAssociation", StringComparison.Ordinal))
            {
                var target = request.Body.Contains("pullRequest", StringComparison.Ordinal) ? "pullRequest" : "issue";
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(JsonSerializer.Serialize(new
                {
                    data = new Dictionary<string, object>
                    {
                        ["repository"] = new Dictionary<string, object>
                        {
                            [target] = new { authorAssociation }
                        }
                    }
                }));

                return;
            }

            await handler(context, request);
        });
        await application.StartAsync();
        var addresses = application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>();
        server.Address = new Uri(addresses?.Addresses.Single() ?? throw new InvalidOperationException("Missing loopback address."));

        return server;
    }

    public async ValueTask DisposeAsync()
        => await _application.DisposeAsync();
}
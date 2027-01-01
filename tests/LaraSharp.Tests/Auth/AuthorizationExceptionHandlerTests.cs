using System.Net;
using LaraSharp.Auth.Access;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class AuthorizationExceptionHandlerTests
{
    [Theory]
    [InlineData("/denied", HttpStatusCode.Forbidden, "")]
    [InlineData("/hidden", HttpStatusCode.NotFound, "")]
    [InlineData("/failure", HttpStatusCode.InternalServerError, "Generic error")]
    public async Task UseExceptionHandler_GenericProvider_HandlesOnlyUnrelatedErrors(string path, HttpStatusCode status, string body)
    {
        var builder = Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(defaultConnectionString: "Data Source=:memory:")
            .WithAuthentication()
            .WithProvider<GenericErrorProvider>();
        builder.NativeBuilder.WebHost.UseTestServer();
        await using var app = await builder.BuildAsync();
        app.Routes.Get("/denied", () => AuthorizationResponse.Deny("Private reason").Authorize());
        app.Routes.Get("/hidden", () => AuthorizationResponse.DenyAsNotFound("Private reason").Authorize());
        app.Routes.Get("/failure", () => Task.FromException(new InvalidOperationException()));
        var token = TestContext.Current.CancellationToken;
        await app.NativeApp.StartAsync(token);
        using var client = app.NativeApp.GetTestClient();

        using var response = await client.GetAsync(path, token);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(body, await response.Content.ReadAsStringAsync(token));
    }

    private sealed class GenericErrorProvider : LaraSharp.Foundation.ServiceProvider
    {
        public override void Boot(Application app)
        {
            app.NativeApp.UseExceptionHandler(error => error.Run(context => context.Response.WriteAsync("Generic error", context.RequestAborted)));
        }
    }
}

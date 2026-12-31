using System.Net;
using LaraSharp.ExampleApp.Providers;
using LaraSharp.ExampleApp.Routes;
using LaraSharp.ExamplePackage.Providers;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace LaraSharp.Tests;

public class ExampleAppTests
{
    [Fact]
    public async Task Routes_ExampleApp_ServesWebAndApiResponses()
    {
        var builder = Application.Configure([])
            .WithDatabase<BrowserAuthHost.Accounts>(_ =>
            {
            })
            .WithAuthentication()
            .WithProvider<ExamplePackageServiceProvider>()
            .WithProvider<ExampleServiceProvider>().WithRoutes<WebRoutes>().WithRoutes<ApiRoutes>(prefix: "/api");
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = await builder.BuildAsync();
        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.NativeApp.GetTestClient();

        using var home = await client.GetAsync("/", TestContext.Current.CancellationToken);
        home.EnsureSuccessStatusCode();
        Assert.Equal("text/html", home.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Laravel for C#", await home.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.False(home.Headers.Contains("X-Example"));

        using var api = await client.GetAsync("/api/hello", TestContext.Current.CancellationToken);
        api.EnsureSuccessStatusCode();
        Assert.Equal("route middleware", Assert.Single(api.Headers.GetValues("X-Example")));
        Assert.Equal("application/json", api.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Hello from Laravel for C#!", await api.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using var user = await client.GetAsync("/api/users/42", TestContext.Current.CancellationToken);
        user.EnsureSuccessStatusCode();
        Assert.Equal("route middleware", Assert.Single(user.Headers.GetValues("X-Example")));
        Assert.Contains("\"id\":42", await user.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using var missing = await client.GetAsync("/api/missing", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.False(missing.Headers.Contains("X-Example"));

        using var sibling = await client.GetAsync("/apiculture", TestContext.Current.CancellationToken);
        Assert.False(sibling.Headers.Contains("X-Example"));

        using var package = await client.GetAsync("/example-package/hello", TestContext.Current.CancellationToken);
        package.EnsureSuccessStatusCode();
        Assert.Equal("Hello from the example package!", await package.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Routes_PackageProviderNotSelected_DoesNotRegisterPackageRoute()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = await builder.BuildAsync();
        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.NativeApp.GetTestClient();

        using var response = await client.GetAsync("/example-package/hello", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
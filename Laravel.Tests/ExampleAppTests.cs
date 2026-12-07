using Laravel.ExampleApp.Routes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace Laravel.Tests;

public class ExampleAppTests
{
    [Fact]
    public async Task Routes_ExampleApp_ServesWebAndApiResponses()
    {
        var builder = Application.Configure([]).WithRoutes<WebRoutes>().WithRoutes<ApiRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

        using var home = await client.GetAsync("/", TestContext.Current.CancellationToken);
        home.EnsureSuccessStatusCode();
        Assert.Equal("text/html", home.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Laravel for C#", await home.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using var api = await client.GetAsync("/api/hello", TestContext.Current.CancellationToken);
        api.EnsureSuccessStatusCode();
        Assert.Equal("application/json", api.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Hello from Laravel for C#!", await api.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
}

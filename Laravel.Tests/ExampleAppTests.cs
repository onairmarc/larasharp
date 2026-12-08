using Laravel.ExampleApp;
using Laravel.ExampleApp.Routes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class ExampleAppTests
{
    [Fact]
    public async Task Routes_ExampleApp_ServesWebAndApiResponses()
    {
        var builder = Application.Configure([]).WithRoutes<WebRoutes>().WithRoutes<ApiRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<ExampleMiddleware>();
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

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
    }
}
using System.Net;
using Laravel.ExampleApp;
using Laravel.ExampleApp.Providers;
using Laravel.ExampleApp.Routes;
using Laravel.ExamplePackage;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Laravel.Tests;

public class ExampleAppTests
{
    [Fact]
    public async Task Commands_ExampleProvider_AppliesRollsBackAndReapplies()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);

        async Task<int> Run(string name) => await Application.ConfigureCommands([name], builder =>
        {
            builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString
            });
            builder.WithProvider<ExampleServiceProvider>();
        }).RunAsync();

        Assert.Equal(0, await Run("migrate"));
        Assert.Equal(0, await Run("migrate"));
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261208001";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await Run("migrate:rollback"));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'items'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await Run("migrate"));
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Routes_ExampleApp_ServesWebAndApiResponses()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Data Source=:memory:"
        });
        builder.WithProvider<ExamplePackageServiceProvider>()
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

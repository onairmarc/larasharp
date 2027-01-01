using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LaraSharp.Auth;
using LaraSharp.Auth.RBAC;
using LaraSharp.ExampleApp.Database;
using LaraSharp.ExampleApp.Models;
using LaraSharp.ExampleApp.Providers;
using LaraSharp.ExampleApp.Routes;
using LaraSharp.ExamplePackage.Providers;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
    public async Task WidgetRoutes_ApiRead_RequiresTokenAbilityUserPermissionAndAvailableStock()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(cancellationToken);
        var builder = Application.Configure([])
            .WithDatabase<ExampleDbContext>(options => options.UseSqlite(connection), ExampleDbContext.ConfigureModels)
            .WithAuthentication()
            .WithApiTokens()
            .WithRBAC()
            .WithRoutes<WidgetRoutes>(prefix: "/api");
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
        await database.Database.EnsureCreatedAsync(cancellationToken);
        var available = new Widget { Name = "Available", Quantity = 3 };
        var soldOut = new Widget { Name = "Sold out", Quantity = 0 };
        database.AddRange(available, soldOut);
        await database.SaveChangesAsync(cancellationToken);

        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = new User { Email = BrowserAuthHost.Email };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var reader = await tokens.CreateTokenAsync(user, "Reader", ["widgets.view"], cancellationToken: cancellationToken);
        var writer = await tokens.CreateTokenAsync(user, "Writer", ["widgets.write"], cancellationToken: cancellationToken);

        await app.NativeApp.StartAsync(cancellationToken);
        using var client = app.NativeApp.GetTestClient();
        var path = $"/api/widgets/{available.Id}";
        client.DefaultRequestHeaders.Authorization = new("Bearer", reader.PlainTextToken);
        using var missingPermission = await client.GetAsync(path, cancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, missingPermission.StatusCode);

        var access = scope.ServiceProvider.GetRequiredService<IRBAC<User>>();
        await access.ForRole("reader").GivePermissionAsync("widgets.view");
        await access.ForUser(user).AssignRoleAsync("reader");
        client.DefaultRequestHeaders.Authorization = new("Bearer", writer.PlainTextToken);
        using var missingAbility = await client.GetAsync(path, cancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, missingAbility.StatusCode);

        client.DefaultRequestHeaders.Authorization = new("Bearer", reader.PlainTextToken);
        using var absent = await client.GetAsync("/api/widgets/999", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
        using var hidden = await client.GetAsync($"/api/widgets/{soldOut.Id}", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);

        using var visible = await client.GetAsync(path, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
        var widget = await visible.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        Assert.Equal(available.Id, widget.GetProperty("id").GetInt64());
        Assert.Equal(available.Name, widget.GetProperty("name").GetString());
        Assert.Equal(available.Quantity, widget.GetProperty("quantity").GetInt32());

        var account = await scope.ServiceProvider.GetRequiredService<ServiceAccounts>().CreateAsync("Inventory", cancellationToken);
        await access.ForServiceAccount(account).AssignRoleAsync("reader");
        var service = await tokens.CreateTokenAsync(account, "Inventory", cancellationToken: cancellationToken);
        client.DefaultRequestHeaders.Authorization = new("Bearer", service.PlainTextToken);
        using var serviceVisible = await client.GetAsync(path, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, serviceVisible.StatusCode);
        using var serviceHidden = await client.GetAsync($"/api/widgets/{soldOut.Id}", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, serviceHidden.StatusCode);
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

using System.Net;
using Laravel.Auth;
using Laravel.ExampleApp.Routes;
using Account = Laravel.ExampleApp.User;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests.TestSupport;

internal sealed class BrowserAuthHost(string? loginPath = "/login") : IAsyncDisposable
{
    internal const string Email = "ada@example.com";
    internal const string Password = "Sample-password-47!";
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly CookieContainer _cookies = new();
    private Application? _app;
    private static readonly Uri Origin = new("https://localhost");
    private HttpClient? _client;
    internal IServiceProvider Services => _app!.NativeApp.Services;

    internal async Task StartAsync()
    {
        var builder = Application.Configure([])
            .WithDatabase<Accounts>(options => options.UseSqlite(_connection))
            .WithAuth<Account>(options => options.LoginPath = loginPath)
            .WithRoutes<AccountRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        _app = await builder.BuildAsync();
        var token = TestContext.Current.CancellationToken;
        await _connection.OpenAsync(token);
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<Accounts>().Database.EnsureCreatedAsync(token);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        Assert.True((await users.CreateAsync(new Account { Email = Email }, Password)).Succeeded);

        _app.Routes.Get("/csrf", (HttpContext context, IAntiforgery csrf) => csrf.GetAndStoreTokens(context).RequestToken!);
        _app.Routes.Post("/attempt", async (Auth<Account> auth, string email, bool remember, bool wrong) =>
        {
            var result = await auth.AttemptAsync(email, wrong ? "wrong" : Password, remember);
            return result.Succeeded && auth.Check() ? Results.Ok() : Results.Unauthorized();
        }).Guest();
        _app.Routes.Get("/private", async (Auth<Account> auth) => $"{auth.Id()}:{(await auth.UserAsync())?.Email}").RequireAuthorization();
        _app.Routes.Get("/api", () => "private").RequireAuthorization().DisableCookieRedirect();
        _app.Routes.Post("/validate", async (Auth<Account> auth) =>
            await auth.ValidateAsync(Email, Password) && auth.Guest() ? Results.NoContent() : Results.BadRequest());
        _app.Routes.Post("/trusted", async (Auth<Account> auth) =>
            await auth.LoginUsingIdAsync(1) && auth.Id() == 1 ? Results.NoContent() : Results.BadRequest());
        _app.Routes.Post("/end", async (Auth<Account> auth) =>
        {
            await auth.LogoutAsync();
            return auth.Guest() && await auth.UserAsync() is null ? Results.NoContent() : Results.BadRequest();
        }).RequireAuthorization();
        await _app.NativeApp.StartAsync(token);
        _client = _app.NativeApp.GetTestClient();
        _client.BaseAddress = Origin;
    }

    internal Task<HttpResponseMessage> LoginAsync(bool remember = false, bool wrong = false, string email = Email)
        => SendAsync($"/attempt?email={email}&remember={remember}&wrong={wrong}", HttpMethod.Post);

    internal async Task<HttpResponseMessage> SendAsync(string path, HttpMethod? method = null, bool csrf = true, HttpContent? content = null)
    {
        var token = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, path) { Content = content };
        if (method == HttpMethod.Post && csrf)
        {
            using var response = await SendAsync("/csrf");
            request.Headers.Add("RequestVerificationToken", await response.Content.ReadAsStringAsync(token));
        }
        var header = _cookies.GetCookieHeader(Origin);
        if (header.Length > 0)
        {
            request.Headers.Add("Cookie", header);
        }
        var result = await _client!.SendAsync(request, token);
        if (result.Headers.TryGetValues("Set-Cookie", out var cookies))
        {
            foreach (var cookie in cookies)
            {
                _cookies.SetCookies(Origin, cookie);
            }
        }
        return result;
    }

    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
        await _connection.DisposeAsync();
    }

    internal sealed class Accounts(DbContextOptions<Accounts> options) : DbContext(options)
    {
        public DbSet<Account> Users => Set<Account>();
    }
}

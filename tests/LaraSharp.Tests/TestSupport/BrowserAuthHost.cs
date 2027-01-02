using System.Net;
using System.Net.Http.Headers;
using LaraSharp.Auth;
using LaraSharp.ExampleApp.Routes;
using Account = LaraSharp.Auth.User;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.TestSupport;

internal sealed class BrowserAuthHost : IAsyncDisposable
{
    internal const string Email = "ada@example.com";
    private const string Password = "Sample-password-47!";
    private readonly SqliteConnection _connection;
    private readonly CookieContainer _cookies = new();
    private readonly Application _app;
    private static readonly Uri Origin = new("https://localhost");
    private readonly HttpClient _client;

    internal IServiceProvider Services
        => _app.NativeApp.Services;

    private BrowserAuthHost(Application app, SqliteConnection connection)
    {
        _app = app;
        _connection = connection;
        _client = app.NativeApp.GetTestClient();
        _client.BaseAddress = Origin;
    }

    internal static Task<BrowserAuthHost> StartWithAccountRoutesAsync()
        => StartAsync(configureRoutes: builder => builder.WithRoutes<AccountRoutes>());

    internal static Task<BrowserAuthHost> StartWithApiTokensAsync(TimeProvider clock, TimeSpan? expiration = null)
        => StartAsync(configureRoutes: builder =>
        {
            builder.NativeBuilder.Services.AddSingleton(clock);
            builder.WithApiTokens(options => options.Expiration = expiration);
        });

    internal static async Task<BrowserAuthHost> StartAsync(string? loginPath = "/login", Action<LaraSharp.Foundation.ApplicationBuilder>? configureRoutes = null,
        bool projectStamp = false)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        Application? app = null;

        try
        {
            var builder = Application.Configure([])
                .WithDatabase<Accounts>(options => options.UseSqlite(connection))
                .WithAuthentication(options =>
                {
                    options.LoginPath = loginPath;
                    options.UseSecurityStampProjection = projectStamp;
                });
            configureRoutes?.Invoke(builder);
            builder.NativeBuilder.WebHost.UseTestServer();
            app = await builder.BuildAsync();
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await SeedAsync(app.NativeApp.Services);
            MapRoutes(app);
            await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);

            return new BrowserAuthHost(app, connection);
        }
        catch
        {
            await using var failedConnection = connection;
            await using var failedApp = app;

            throw;
        }
    }

    private static async Task SeedAsync(IServiceProvider services)
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<Accounts>().Database.EnsureCreatedAsync(token);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        Assert.True((await users.CreateAsync(new Account { Email = Email }, Password)).Succeeded);
    }

    private static void MapRoutes(Application app)
    {
        app.Routes.Get("/csrf", (HttpContext context, IAntiforgery csrf) => csrf.GetAndStoreTokens(context).RequestToken!);
        app.Routes.Post("/csrf/required", () => Results.NoContent()).WithMetadata(new RequireAntiforgeryTokenAttribute());
        app.Routes.Post("/csrf/disabled", () => Results.NoContent()).DisableAntiforgery();
        app.Routes.Get("/guest", () => "guest").Guest();
        app.Routes.Post("/attempt", async (Auth<Account> auth, string email, bool remember, bool wrong) =>
        {
            var result = await auth.AttemptAsync(email, wrong ? "wrong" : Password, remember);

            return result.Succeeded && auth.Check() ? Results.Ok() : Results.Unauthorized();
        }).Guest();
        app.Routes.Get("/private", async (Auth<Account> auth) => $"{auth.Id()}:{(await auth.UserAsync())?.Email}").RequireAuthorization();
        app.Routes.Prefix("/api").Group(api =>
        {
            api.Get("/", () => "private");
            api.Get("/anonymous", () => "anonymous").AllowAnonymous();
            api.Post("/messages", (Message message) => Results.Ok(message));
            api.Prefix("/settings").Group(settings => settings.Get("/profile", () => "profile"));
        }).RequireApiAuth();
        app.Routes.Get("/api/public", () => "public");
        app.Routes.Post("/validate", async (Auth<Account> auth) =>
            await auth.ValidateAsync(Email, Password) && auth.Guest() ? Results.NoContent() : Results.BadRequest());
        app.Routes.Post("/trusted", async (Auth<Account> auth) =>
            await auth.LoginUsingIdAsync(1) && auth.Id() == 1 ? Results.NoContent() : Results.BadRequest());
        app.Routes.Post("/end", async (Auth<Account> auth) =>
        {
            await auth.LogoutAsync();

            return auth.Guest() && await auth.UserAsync() is null ? Results.NoContent() : Results.BadRequest();
        }).RequireAuthorization();
    }

    internal sealed record Message(string Text);

    internal Task<HttpResponseMessage> LoginAsync(bool remember = false, bool wrong = false, string email = Email, bool csrf = true)
        => SendAsync($"/attempt?email={email}&remember={remember}&wrong={wrong}", HttpMethod.Post, csrf);

    internal async Task<HttpResponseMessage> LoginViaFormAsync(bool? remember = null, string? returnUrl = null, string password = Password)
    {
        using var page = await SendAsync("/login");
        page.EnsureSuccessStatusCode();
        var html = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var fields = new Dictionary<string, string>
        {
            ["email"] = Email,
            ["password"] = password
        };

        if (remember is bool rememberMe)
        {
            fields["remember"] = rememberMe ? "1" : "0";
        }

        if (returnUrl is not null)
        {
            fields["ReturnUrl"] = returnUrl;
        }

        return await PostFormAsync("/login", html, fields);
    }

    internal static void AssertLoginCookie(HttpResponseMessage login, bool remember)
    {
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"), value => value.Contains("Identity.Application"));
        Assert.Equal(remember, cookie.Contains("expires=", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
    }

    internal Task<HttpResponseMessage> PostFormAsync(string path, string html, Dictionary<string, string> fields)
    {
        const string name = "__RequestVerificationToken";
        var token = Assert.Single(html.Split($"name=\"{name}\" value=\"").Skip(1)).Split('"')[0];
        var form = new FormUrlEncodedContent(fields.Append(new KeyValuePair<string, string>(name, WebUtility.HtmlDecode(token))));

        return SendAsync(path, HttpMethod.Post, csrf: false, form);
    }

    internal async Task<HttpResponseMessage> SendBearerAsync(string path, string credential, HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);

        return await SendAsync(request);
    }

    internal async Task<HttpResponseMessage> SendAsync(string path, HttpMethod? method = null, bool csrf = true, HttpContent? content = null)
    {
        var token = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, path) { Content = content };

        if (method == HttpMethod.Post && csrf)
        {
            using var response = await SendAsync("/csrf");
            request.Headers.Add("RequestVerificationToken", await response.Content.ReadAsStringAsync(token));
        }

        return await SendAsync(request);
    }

    internal async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        var header = _cookies.GetCookieHeader(Origin);

        if (header.Length > 0)
        {
            request.Headers.Add("Cookie", header);
        }

        var result = await _client.SendAsync(request, TestContext.Current.CancellationToken);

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
        await using var connection = _connection;
        await using var app = _app;
        _client.Dispose();
    }

    internal sealed class Accounts(DbContextOptions<Accounts> options) : DbContext(options);
}

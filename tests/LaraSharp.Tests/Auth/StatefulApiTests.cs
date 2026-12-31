using System.Net;
using System.Net.Http.Json;
using LaraSharp.Auth;
using LaraSharp.Routing;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class StatefulApiTests
{
    [Theory]
    [InlineData("https://API.example.test:443", null, null, true)]
    [InlineData("http://api.example.test", null, null, false)]
    [InlineData("https://api.example.test:8443", null, null, false)]
    [InlineData("https://app.example.test", null, null, true)]
    [InlineData("https://app.example.test.attacker.test", null, null, false)]
    [InlineData("https://attacker.test@app.example.test", null, null, false)]
    [InlineData("https://app.example.test/path", null, null, false)]
    [InlineData("http://localhost:5173", null, null, true)]
    [InlineData("http://localhost:5174", null, null, false)]
    [InlineData("null", "https://api.example.test/", null, false)]
    [InlineData("https://attacker.test", "https://api.example.test/", null, false)]
    [InlineData(null, "https://app.example.test/page?id=1", "same-site", true)]
    [InlineData(null, "https://api.example.test/page?filter[name]=Ada", null, true)]
    [InlineData(null, "https://attacker.test/", null, false)]
    [InlineData(null, null, "cross-site", false)]
    [InlineData(null, null, "same-site", false)]
    [InlineData(null, null, "same-origin", true)]
    [InlineData(null, null, "none", true)]
    [InlineData(null, null, null, true)]
    public void IsFirstParty_BrowserHeaders_RequiresTrustedSource(string? origin, string? referer, string? site, bool expected)
    {
        var request = new DefaultHttpContext().Request;
        request.Scheme = "https";
        request.Host = new HostString("api.example.test");
        request.Headers.Origin = origin;
        request.Headers.Referer = referer;
        request.Headers["Sec-Fetch-Site"] = site;
        var options = ApiTokenOptions.Create(tokens => tokens.StatefulDomains = ["app.example.test:443", "localhost:5173"]);

        Assert.Equal(expected, StatefulApi.IsFirstParty(request, options));
    }

    [Fact]
    public async Task RequireApiAuth_ChangingInjectedOptions_CannotExtendTokenLifetime()
    {
        var clock = new TestClock();
        var lifetime = TimeSpan.FromHours(1);
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
        {
            builder.NativeBuilder.Services.AddSingleton<TimeProvider>(clock);
            builder.WithApiTokens(options => options.Expiration = lifetime).WithRoutes<SpaRoutes>();
        });
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var issued = await tokens.CreateTokenAsync(new User { Id = 1 }, "phone", cancellationToken: TestContext.Current.CancellationToken);
        using var before = await host.SendBearerAsync("/api", issued.PlainTextToken);
        before.EnsureSuccessStatusCode();
        using var mutation = await host.SendAsync("/change-options");
        mutation.EnsureSuccessStatusCode();
        clock.Advance(lifetime);

        using var expired = await host.SendBearerAsync("/api", issued.PlainTextToken);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [Fact]
    public async Task RequireApiAuth_SignedInBrowser_RestrictsCookieToTrustedOrigins()
    {
        string[] domains = ["localhost:5173"];
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
            builder.WithApiTokens(options => options.StatefulDomains = domains).WithRoutes<SpaRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        domains[0] = "attacker.test";
        using var mutation = await host.SendAsync("/change-options");
        mutation.EnsureSuccessStatusCode();

        using var foreign = new HttpRequestMessage(HttpMethod.Get, "/api");
        foreign.Headers.Add("Origin", "https://attacker.test");
        using var rejected = await host.SendAsync(foreign);
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);

        using var trusted = new HttpRequestMessage(HttpMethod.Get, "/api");
        trusted.Headers.Add("Origin", "https://localhost:5173");
        using var accepted = await host.SendAsync(trusted);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task RequireApiAuth_TrustedSpa_PreflightAndChallengesUseApplicationCorsPolicy()
    {
        const string origin = "https://localhost:5173";
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
        {
            builder.NativeBuilder.Services.AddCors(cors => cors.AddDefaultPolicy(policy =>
                policy.WithOrigins(origin).AllowCredentials().WithMethods("POST").WithHeaders("X-XSRF-TOKEN")));
            builder.WithApiTokens(options => options.StatefulDomains = ["localhost:5173"]);
        });
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/messages");
        preflight.Headers.Add("Origin", origin);
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "X-XSRF-TOKEN");
        using var result = await host.SendAsync(preflight);
        Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
        Assert.Equal(origin, Assert.Single(result.Headers.GetValues("Access-Control-Allow-Origin")));

        using var post = new HttpRequestMessage(HttpMethod.Post, "/api/messages");
        post.Headers.Add("Origin", origin);
        using var denied = await host.SendAsync(post);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.Equal("true", Assert.Single(denied.Headers.GetValues("Access-Control-Allow-Credentials")));
    }

    [Fact]
    public async Task MapCsrfCookie_SignedInBrowser_AcceptsReadableTokenForApiWrites()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRoutes<SpaRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var response = await host.SendAsync("/csrf-cookie");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var cookies = SetCookieHeaderValue.ParseList(response.Headers.GetValues("Set-Cookie").ToArray());
        var token = Assert.Single(cookies, cookie => cookie.Name == "XSRF-TOKEN");
        Assert.False(token.HttpOnly);
        Assert.True(token.Secure);
        Assert.False(token.Domain.HasValue);
        Assert.True(response.Headers.CacheControl?.NoStore);

        using var write = new HttpRequestMessage(HttpMethod.Post, "/api/messages")
        {
            Content = JsonContent.Create(new BrowserAuthHost.Message("Hello"))
        };
        write.Headers.Add("X-XSRF-TOKEN", token.Value.ToString());
        using var result = await host.SendAsync(write);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
    }

    [Fact]
    public async Task MapCsrfCookie_ConflictingHeaders_PreservesNativeAntiforgeryValidation()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRoutes<SpaRoutes>());
        using var response = await host.SendAsync("/csrf-cookie");
        var cookies = SetCookieHeaderValue.ParseList(response.Headers.GetValues("Set-Cookie").ToArray());
        var token = Assert.Single(cookies, cookie => cookie.Name == "XSRF-TOKEN");
        using var write = new HttpRequestMessage(HttpMethod.Post, "/csrf/required");
        write.Headers.Add("X-XSRF-TOKEN", token.Value.ToString());
        write.Headers.Add("RequestVerificationToken", "invalid");
        using var result = await host.SendAsync(write);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task MapCsrfCookie_UntrustedOrigin_RejectsBootstrapWithoutSettingCookies()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRoutes<SpaRoutes>());
        using var request = new HttpRequestMessage(HttpMethod.Get, "/csrf-cookie");
        request.Headers.Add("Origin", "https://attacker.test");
        using var response = await host.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task MapCsrfCookie_TrustedSibling_SharesOnlyTheRequestToken()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens(options =>
        {
            options.StatefulDomains = ["app.example.test"];
            options.CsrfCookieDomain = "example.test";
        }).WithRoutes<SpaRoutes>());
        using var mutation = await host.SendAsync("/change-options");
        mutation.EnsureSuccessStatusCode();
        using var client = Assert.IsType<TestServer>(host.Services.GetRequiredService<IServer>()).CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.example.test/csrf-cookie");
        request.Headers.Add("Origin", "https://app.example.test");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var cookies = SetCookieHeaderValue.ParseList(response.Headers.GetValues("Set-Cookie").ToArray());
        var token = Assert.Single(cookies, cookie => cookie.Name == "XSRF-TOKEN");
        Assert.Equal("example.test", token.Domain.Value);
        Assert.False(token.HttpOnly);
        var companion = Assert.Single(cookies, cookie => cookie.HttpOnly);
        Assert.False(companion.Domain.HasValue);
    }

    public sealed class SpaRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.MapCsrfCookie();
            routes.Get("/change-options", (ApiTokenOptions options) =>
            {
                options.Expiration = null;
                Array.Fill(options.StatefulDomains, "attacker.test");
                options.CsrfCookieDomain = null;

                return Results.NoContent();
            });
        }
    }
}
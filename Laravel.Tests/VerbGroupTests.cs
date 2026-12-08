using System.Net;
using Laravel.Routing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace Laravel.Tests;

public class VerbGroupTests
{
    [Theory]
    [InlineData("GET", "get")]
    [InlineData("HEAD", "get")]
    [InlineData("POST", "post")]
    [InlineData("PUT", "put")]
    [InlineData("PATCH", "patch")]
    [InlineData("DELETE", "delete")]
    [InlineData("OPTIONS", "options")]
    [InlineData("QUERY", "query")]
    [InlineData("POST", "match")]
    [InlineData("PUT", "match")]
    [InlineData("CUSTOM", "any")]
    public async Task Routes_MatchMethods_ForDelegatesAndActions(string method, string path)
    {
        var builder = Application.Configure([]).WithRoutes<VerbRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        foreach (var kind in new[] { "delegate", "mvc" })
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), $"/api/v1/{kind}/{path}/42");
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            if (method != "HEAD")
            {
                Assert.Equal("42", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            }
        }
    }

    [Theory]
    [InlineData("POST", "get")]
    [InlineData("HEAD", "match")]
    [InlineData("HEAD", "exact")]
    [InlineData("GET", "post")]
    public async Task Routes_WrongMethod_ReturnsMethodNotAllowed(string method, string path)
    {
        var builder = Application.Configure([]).WithRoutes<VerbRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        foreach (var kind in new[] { "delegate", "mvc" })
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), $"/api/v1/{kind}/{path}/42");
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        }
    }

    [Fact]
    public async Task Group_NamePrefixesApplyAfterRegistration()
    {
        var builder = Application.Configure([]).WithRoutes<VerbRoutes>();
        await using var app = builder.Build();
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).ToArray();
        Assert.Contains(endpoints, endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "api.v1.delegate.get");
        Assert.Contains(endpoints, endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "api.v1.mvc.get");
        var named = Assert.Single(endpoints, endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "api.v1.mvc.get");
        Assert.Equal(["GET", "HEAD"], named.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods);
    }

    [Fact]
    public void Match_EmptyMethods_Throws()
    {
        var router = new Router();
        Assert.Throws<ArgumentException>(() => router.Match([], "/", () => "value"));
    }

    [Fact]
    public void Group_DuplicateComposedNames_Throws()
    {
        var builder = Application.Configure([]).WithRoutes<DuplicateGroupNames>();
        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public async Task Group_RootAndTrailingSlash_PreservePatterns()
    {
        var builder = Application.Configure([]).WithRoutes<SlashRoutes>();
        await using var app = builder.Build();
        var patterns = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>().Select(endpoint => endpoint.RoutePattern.RawText).ToArray();
        Assert.Contains("/", patterns);
        Assert.Contains("/api/", patterns);
        Assert.Contains("/api/item/", patterns);
    }

    public sealed class DuplicateGroupNames : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/one", () => "one").Name("api.show");
            routes.Group("/api", group =>
            {
                group.Get("/two", () => "two").Name("show");
                group.NamePrefix("api.");
            });
        }
    }

    public sealed class SlashRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/", () => "root");
            routes.Group("/api/", group =>
            {
                group.Get("/", () => "api");
                group.Get("item/", () => "item");
            });
        }
    }

    public sealed class VerbRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Group("/api/", api =>
            {
                api.Group("v1/", group =>
                {
                    group.Get("/delegate/get/{id}", (int id) => id.ToString()).Name("delegate.get");
                    group.Post("/delegate/post/{id}", (int id) => id.ToString());
                    group.Put("/delegate/put/{id}", (int id) => id.ToString());
                    group.Patch("/delegate/patch/{id}", (int id) => id.ToString());
                    group.Delete("/delegate/delete/{id}", (int id) => id.ToString());
                    group.Options("/delegate/options/{id}", (int id) => id.ToString());
                    group.Query("/delegate/query/{id}", (int id) => id.ToString());
                    group.Match(["POST", "PUT"], "/delegate/match/{id}", (int id) => id.ToString());
                    group.Match(["GET"], "/delegate/exact/{id}", (int id) => id.ToString());
                    group.Any("/delegate/any/{id}", (int id) => id.ToString());
                    group.GetAction<VerbController, IActionResult>("/mvc/get/{id}", c => c.Show(default)).Name("mvc.get");
                    group.PostAction<VerbController, IActionResult>("/mvc/post/{id}", c => c.Show(default));
                    group.PutAction<VerbController, IActionResult>("/mvc/put/{id}", c => c.Show(default));
                    group.PatchAction<VerbController, IActionResult>("/mvc/patch/{id}", c => c.Show(default));
                    group.DeleteAction<VerbController, IActionResult>("/mvc/delete/{id}", c => c.Show(default));
                    group.OptionsAction<VerbController, IActionResult>("/mvc/options/{id}", c => c.Show(default));
                    group.QueryAction<VerbController, IActionResult>("/mvc/query/{id}", c => c.Show(default));
                    group.MatchAction<VerbController, IActionResult>(["POST", "PUT"], "/mvc/match/{id}", c => c.Show(default));
                    group.MatchAction<VerbController, IActionResult>(["GET"], "/mvc/exact/{id}", c => c.Show(default));
                    group.AnyAction<VerbController, IActionResult>("/mvc/any/{id}", c => c.Show(default));
                    group.NamePrefix("v1.");
                });
                api.NamePrefix("api.");
            });
        }
    }
}

public sealed class VerbController : ControllerBase
{
    public IActionResult Show(int id) => Content(id.ToString());
}
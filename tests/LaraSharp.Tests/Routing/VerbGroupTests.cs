using System.Net;
using LaraSharp.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace LaraSharp.Tests;

public class VerbGroupTests
{
    [Theory]
    [InlineData("GET", "get")]
    [InlineData("POST", "post")]
    [InlineData("PUT", "put")]
    [InlineData("PATCH", "patch")]
    [InlineData("DELETE", "delete")]
    [InlineData("OPTIONS", "options")]
    [InlineData("QUERY", "query")]
    [InlineData("POST", "match")]
    [InlineData("PUT", "match")]
    [InlineData("CUSTOM", "any")]
    public async Task Wrapper_Verbs_ForwardToNativeEndpoints(string method, string path)
    {
        var builder = Application.Configure([]).WithRoutes<WrapperVerbRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = (await builder.BuildAsync()).NativeApp;
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();

        using var request = new HttpRequestMessage(new HttpMethod(method), "/" + path);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(path, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("GET", "get")]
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

        await using var app = (await builder.BuildAsync()).NativeApp;
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();

        foreach (var kind in new[] { "delegate", "service" })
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

        await using var app = (await builder.BuildAsync()).NativeApp;
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();

        foreach (var kind in new[] { "delegate", "service" })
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
        await using var app = (await builder.BuildAsync()).NativeApp;

        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).ToArray();
        Assert.Contains(endpoints, endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "api.v1.delegate.get");
        Assert.Contains(endpoints, endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "api.v1.service.get");
        var named = Assert.Single(endpoints, endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "api.v1.service.get");
        Assert.Equal(["GET"], named.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods);
    }

    [Fact]
    public async Task Match_EmptyMethods_UsesNativeMapping()
    {
        await using var app = (await Application.Configure([]).BuildAsync()).NativeApp;
        var router = new Router(app);

        Assert.NotNull(router.Match([], "/", () => "value"));
    }

    [Fact]
    public async Task Group_DuplicateNames_AreRecordedByNativeEndpoints()
    {
        var builder = Application.Configure([]).WithRoutes<DuplicateGroupNames>();
        await using var app = (await builder.BuildAsync()).NativeApp;

        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints);
        Assert.Equal(2, endpoints.Count(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "api.show"));
    }

    [Fact]
    public async Task Group_RootAndTrailingSlash_PreservePatterns()
    {
        var builder = Application.Configure([]).WithRoutes<SlashRoutes>();
        await using var app = (await builder.BuildAsync()).NativeApp;

        var patterns = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>().Select(endpoint => endpoint.RoutePattern.RawText).ToArray();
        Assert.Contains("/", patterns);
        Assert.Contains("/api/", patterns);
        Assert.Contains("/api/item/", patterns);
    }

    public sealed class WrapperVerbRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/get", () => "get");
            routes.Post("/post", () => "post");
            routes.Put("/put", () => "put");
            routes.Patch("/patch", () => "patch");
            routes.Delete("/delete", () => "delete");
            routes.Options("/options", () => "options");
            routes.Query("/query", () => "query");
            routes.Match(["POST", "PUT"], "/match", () => "match");
            routes.Any("/any", () => "any");
        }
    }

    public sealed class DuplicateGroupNames : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/one", () => "one").WithName("api.show");
            routes.Group("/api").MapGet("/two", () => "two").WithName("api.show");
        }
    }

    public sealed class SlashRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/", () => "root");
            var group = routes.Group("/api/");
            group.MapGet("/", () => "api");
            group.MapGet("item/", () => "item");
        }
    }

    public sealed class VerbRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            var group = routes.Group("/api").MapGroup("/v1");
            group.MapGet("/delegate/get/{id}", (int id) => id.ToString()).WithName("api.v1.delegate.get");
            group.MapPost("/delegate/post/{id}", (int id) => id.ToString());
            group.MapPut("/delegate/put/{id}", (int id) => id.ToString());
            group.MapPatch("/delegate/patch/{id}", (int id) => id.ToString());
            group.MapDelete("/delegate/delete/{id}", (int id) => id.ToString());
            group.MapMethods("/delegate/options/{id}", ["OPTIONS"], (int id) => id.ToString());
            group.MapMethods("/delegate/query/{id}", ["QUERY"], (int id) => id.ToString());
            group.MapMethods("/delegate/match/{id}", ["POST", "PUT"], (int id) => id.ToString());
            group.MapMethods("/delegate/exact/{id}", ["GET"], (int id) => id.ToString());
            group.Map("/delegate/any/{id}", (int id) => id.ToString());
            group.MapGet("/service/get/{id}", (int id) => Results.Text(id.ToString())).WithName("api.v1.service.get");
            group.MapPost("/service/post/{id}", (int id) => Results.Text(id.ToString()));
            group.MapPut("/service/put/{id}", (int id) => Results.Text(id.ToString()));
            group.MapPatch("/service/patch/{id}", (int id) => Results.Text(id.ToString()));
            group.MapDelete("/service/delete/{id}", (int id) => Results.Text(id.ToString()));
            group.MapMethods("/service/options/{id}", ["OPTIONS"], (int id) => Results.Text(id.ToString()));
            group.MapMethods("/service/query/{id}", ["QUERY"], (int id) => Results.Text(id.ToString()));
            group.MapMethods("/service/match/{id}", ["POST", "PUT"], (int id) => Results.Text(id.ToString()));
            group.MapMethods("/service/exact/{id}", ["GET"], (int id) => Results.Text(id.ToString()));
            group.Map("/service/any/{id}", (int id) => Results.Text(id.ToString()));
        }
    }
}

public sealed class VerbController
{
    public IResult Show(int id)
        => Results.Text(id.ToString());
}
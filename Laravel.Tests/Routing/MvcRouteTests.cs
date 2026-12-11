using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using System.Text;
using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace Laravel.Tests;

public class MvcRouteTests
{
    // Controllers live in this assembly. Add it explicitly so discovery does not depend on the runner's entry
    // assembly, which differs between dotnet test and IDE test runners.
    private static IMvcBuilder AddTestControllers(IServiceCollection services, Action<MvcOptions>? configure = null)
    {
        return configure is null
            ? services.AddControllers()
            : services.AddControllers(configure)
        .AddApplicationPart(typeof(MvcRouteTests).Assembly);
    }

    [Fact]
    public async Task TypedRoute_BindsValuesAndHidesUnregisteredActions()
    {
        var builder = Application.Configure([]).WithRoutes<MvcRoutes>();

        AddTestControllers(builder.NativeBuilder.Services);
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = (await builder.BuildAsync()).NativeApp;
        app.MapControllers();

        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();

        var endpoint = Assert.Single(((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints),
            candidate => candidate.DisplayName?.Contains("/typed/{id}", StringComparison.Ordinal) == true);
        Assert.NotNull(endpoint.Metadata.GetMetadata<IHttpMethodMetadata>());
        Assert.Equal("42", await client.GetStringAsync("/typed/42", TestContext.Current.CancellationToken));

        using var head = new HttpRequestMessage(HttpMethod.Head, "/typed/42");

        using var headResponse = await client.SendAsync(head, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, headResponse.StatusCode);
        Assert.False(headResponse.Headers.Contains("X-Filtered"));

        using var wrongMethod = await client.PostAsync("/typed/42", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);

        using var native = await client.GetAsync("/native", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, native.StatusCode);
        Assert.Equal("yes", Assert.Single(native.Headers.GetValues("X-Filtered")));
    }

    [Fact]
    public async Task TypedRoutes_BindOptionalAndBodyAndValidateModel()
    {
        var builder = Application.Configure([]).WithRoutes<BindingRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = (await builder.BuildAsync()).NativeApp;
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();
        Assert.Equal("7", await client.GetStringAsync("/optional", TestContext.Current.CancellationToken));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/body");
        request.Content = new StringContent("{\"name\":\"Ada\"}", Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        Assert.Contains("Ada", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using var invalid = new HttpRequestMessage(HttpMethod.Get, "/body");
        invalid.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        using var invalidResponse = await client.SendAsync(invalid, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, invalidResponse.StatusCode);
    }

    [Fact]
    public async Task MultipleRoutesForAction_WithSameParameters_BothWork()
    {
        var builder = Application.Configure([]).WithRoutes<MultipleRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        await using var app = (await builder.BuildAsync()).NativeApp;

        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();
        Assert.Equal("1", await client.GetStringAsync("/first/1", TestContext.Current.CancellationToken));
        Assert.Equal("2", await client.GetStringAsync("/second/2", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TypedRoutes_SupportAsyncAndVoidWithoutExecutingPlaceholders()
    {
        var builder = Application.Configure([]).WithRoutes<AsyncRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        await using var app = (await builder.BuildAsync()).NativeApp;

        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();
        Assert.Equal("23", await client.GetStringAsync("/async/23", TestContext.Current.CancellationToken));
        Assert.Equal("text:abc", await client.GetStringAsync("/text/abc", TestContext.Current.CancellationToken));

        using var response = await client.GetAsync("/void", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Router_MapsHandlerToNativeBuilder()
    {
        await using var app = (await Application.Configure([]).BuildAsync()).NativeApp;
        var router = new Router(app);

        Assert.NotNull(router.Get("/handler", () => Results.Ok()));
    }

    [Fact]
    public async Task Router_DelegateRegistrations_ReturnNativeBuilders()
    {
        await using var app = (await Application.Configure([]).BuildAsync()).NativeApp;
        var router = new Router(app);

        Assert.NotNull(router.Get("/delegate", (int id) => id));
        Assert.NotNull(router.Get("/action/{id}", (int id) => Results.Ok(id)));
        Assert.NotNull(router.Get("/void", () => { }));
    }

    [Theory]
    [InlineData("/[controller]")]
    [InlineData("/[action]")]
    public async Task Router_ReplacementToken_UsesNativePatternValidation(string pattern)
    {
        await using var app = (await Application.Configure([]).BuildAsync()).NativeApp;
        var router = new Router(app);

        Assert.NotNull(router.Get(pattern, () => "value"));
        Assert.NotNull(router.Get("/value", () => "value").WithName(pattern));
    }

    [Fact]
    public async Task Build_NativeBuildersRemainAvailable()
    {
        var holder = new RouteHolder();
        var builder = Application.Configure([]).WithRoutes<CapturedRoutes>();
        builder.NativeBuilder.Services.AddSingleton(holder);

        await using var wrapper = await builder.BuildAsync();

        Assert.Same(wrapper.Routes, holder.Router);
        Assert.NotNull(holder.Router!.Get("/late", () => "late"));
        Assert.NotNull(holder.Registration!.WithName("captured"));
    }

    [Fact]
    public async Task EarlyDiscovery_UsesNativeMvcServices()
    {
        var builder = Application.Configure([]).WithRoutes<DiscoveryRoutes>();
        AddTestControllers(builder.NativeBuilder.Services);

        await using var app = (await builder.BuildAsync()).NativeApp;

        Assert.NotNull(app.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors);
    }

    [Theory]
    [InlineData(typeof(UndiscoveredRoutes), "/hidden")]
    [InlineData(typeof(AttributeRoutes), "/attribute")]
    [InlineData(typeof(ControllerConstraintRoutes), "/constrained")]
    [InlineData(typeof(InvalidExpressionRoutes), "/invalid")]
    [InlineData(typeof(MismatchedParameterRoutes), "/second/1")]
    public async Task Build_NativeHandlers_AreMapped(Type definition, string path)
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton(typeof(IRouteDefinition), definition);
        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = (await builder.BuildAsync()).NativeApp;
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Build_ChangeProvider_DoesNotBlockNativeRouting()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton<IActionDescriptorChangeProvider, ChangeProvider>();

        await using var app = (await builder.BuildAsync()).NativeApp;

        Assert.NotNull(app.Services.GetRequiredService<IActionDescriptorChangeProvider>());
    }

    [Fact]
    public async Task Build_AlteredMvcModel_DoesNotBlockNativeRouting()
    {
        var builder = Application.Configure([]).WithRoutes<MvcRoutes>();
        AddTestControllers(builder.NativeBuilder.Services,
            options => options.Conventions.Add(new ChangeRouteConvention()));

        await using var app = (await builder.BuildAsync()).NativeApp;

        Assert.Contains(((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints),
            endpoint => endpoint.DisplayName?.Contains("/typed/{id}", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Build_MvcConvention_DoesNotBlockNativeRouting()
    {
        var builder = Application.Configure([]).WithRoutes<MvcRoutes>();
        AddTestControllers(builder.NativeBuilder.Services,
            options => options.Conventions.Add(new SuppressMatchingConvention()));

        await using var app = (await builder.BuildAsync()).NativeApp;

        Assert.Contains(((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints),
            endpoint => endpoint.DisplayName?.Contains("/typed/{id}", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task SeparateHosts_KeepRoutesIsolated()
    {
        var first = Application.Configure([]).WithRoutes<MvcRoutes>();
        var second = Application.Configure([]).WithRoutes<BindingRoutes>();
        first.NativeBuilder.WebHost.UseTestServer();
        second.NativeBuilder.WebHost.UseTestServer();
        var hosts = await Task.WhenAll(Task.Run(first.BuildAsync, TestContext.Current.CancellationToken),
            Task.Run(second.BuildAsync, TestContext.Current.CancellationToken));
        await using var app1 = hosts[0].NativeApp;
        await using var app2 = hosts[1].NativeApp;
        await Task.WhenAll(app1.StartAsync(TestContext.Current.CancellationToken), app2.StartAsync(TestContext.Current.CancellationToken));
        using var client1 = app1.GetTestClient();
        using var client2 = app2.GetTestClient();
        using var response1 = await client1.GetAsync("/optional", TestContext.Current.CancellationToken);
        using var response2 = await client2.GetAsync("/typed/1", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response1.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, response2.StatusCode);
    }

    public sealed class MvcRoutes : IRouteDefinition
    {
        public void Map(Router routes) => routes.Get("/typed/{id}", (int id) => Results.Text(id.ToString(CultureInfo.InvariantCulture)));
    }

    public sealed class RouteHolder
    {
        public Router? Router { get; set; }
        public RouteHandlerBuilder? Registration { get; set; }
    }

    public sealed class CapturedRoutes(RouteHolder holder) : IRouteDefinition
    {
        public void Map(Router routes)
        {
            holder.Router = routes;
            holder.Registration = routes.Get("/captured", () => "captured");
        }
    }

    public sealed class BindingRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/optional/{id?}", (int? id) => Results.Text((id ?? 7).ToString(CultureInfo.InvariantCulture)));
            routes.Get("/body", ([FromBody] BodyInput input) => Results.Ok(input));
        }
    }

    public sealed class AsyncRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/async/{id}", (int id) => Task.FromResult(Results.Text(id.ToString(CultureInfo.InvariantCulture))));
            routes.Get("/void", () => { });
            routes.Get("/text/{value}", (string value) => Results.Text("text:" + value));
        }

        public static int ThrowPlaceholder() => throw new InvalidOperationException("The expression was executed.");
    }

    public sealed class DiscoveryRoutes : IRouteDefinition
    {
        public DiscoveryRoutes(IActionDescriptorCollectionProvider descriptors)
        {
            _ = descriptors.ActionDescriptors;
        }

        public void Map(Router routes)
        {
        }
    }

    public sealed class DuplicateNames : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/one", () => "one").WithName("same");
            routes.Get("/two", () => "two").WithName("same");
        }
    }

    public sealed class UndiscoveredRoutes : IRouteDefinition
    {
        public void Map(Router routes) => routes.Get("/hidden", () => Results.Ok());
    }

    public sealed class AttributeRoutes : IRouteDefinition
    {
        public void Map(Router routes) => routes.Get("/attribute", () => Results.Ok());
    }

    public sealed class ControllerConstraintRoutes : IRouteDefinition
    {
        public void Map(Router routes) => routes.Get("/constrained", () => Results.Ok());
    }

    public sealed class InvalidExpressionRoutes : IRouteDefinition
    {
        public void Map(Router routes)
            => routes.Get("/invalid", () => Results.Ok());
    }

    public sealed class MismatchedParameterRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/first/{id}", (int id) => Results.Text(id.ToString(CultureInfo.InvariantCulture)));
            routes.Get("/second/{other}", (int other) => Results.Text(other.ToString(CultureInfo.InvariantCulture)));
        }
    }

    public sealed class MultipleRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/first/{id}", (int id) => Results.Text(id.ToString(CultureInfo.InvariantCulture)));
            routes.Get("/second/{id}", (int id) => Results.Text(id.ToString(CultureInfo.InvariantCulture)));
        }
    }

    public sealed class ChangeProvider : IActionDescriptorChangeProvider
    {
        public IChangeToken GetChangeToken() => new CancellationChangeToken(CancellationToken.None);
    }

    public sealed class ChangeRouteConvention : IApplicationModelConvention
    {
        public void Apply(ApplicationModel application)
        {
            foreach (var selector in application.Controllers.SelectMany(controller => controller.Actions).SelectMany(action => action.Selectors))
            {
                selector.AttributeRouteModel!.Template = "/changed";
            }
        }
    }

    public sealed class SuppressMatchingConvention : IApplicationModelConvention
    {
        public void Apply(ApplicationModel application)
        {
            foreach (var selector in application.Controllers.SelectMany(controller => controller.Actions).SelectMany(action => action.Selectors))
            {
                selector.AttributeRouteModel!.SuppressPathMatching = true;
            }
        }
    }
}

public sealed class ValuesController
{
    [TestActionMetadata]
    public IResult Show([FromRoute(Name = "id")] int value) => Results.Text(value.ToString(CultureInfo.InvariantCulture));

    public IResult Show(string value) => Results.Text("text:" + value);

    public IResult Hidden() => Results.Text("hidden");

    [NonAction]
    public IResult NotAnAction() => Results.Ok();

    public IResult Optional(int id = 7) => Results.Text(id.ToString(CultureInfo.InvariantCulture));

    public IResult Body([FromBody] BodyInput input) => Results.Ok(input);

    public Task<IResult> Async(int id) => Task.FromResult(Results.Text(id.ToString(CultureInfo.InvariantCulture)));

    public void NoContentAction()
    {
    }
}

public sealed class TestFilterAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context) => context.HttpContext.Response.Headers["X-Filtered"] = "yes";
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class TestActionMetadataAttribute : Attribute;

public sealed class BodyInput
{
    [Required]
    public string? Name { get; set; }
}

[Route("native")]
[TestFilter]
public sealed class AttributedController : ControllerBase
{
    [HttpGet]
    public IActionResult Show() => Ok();
}

[MethodConstraint]
public sealed class ConstrainedController : ControllerBase
{
    public IActionResult Show() => Ok();
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class MethodConstraintAttribute : Attribute, IHttpMethodMetadata
{
    public bool AcceptCorsPreflight => false;
    public IReadOnlyList<string> HttpMethods => ["POST"];
}

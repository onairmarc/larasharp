using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using System.Text;
using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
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
    [Fact]
    public async Task TypedRoute_BindsValuesAndHidesUnregisteredActions()
    {
        var builder = Application.Configure([]).WithRoutes<MvcRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        await using var app = builder.Build();
        app.MapControllers();
        app.MapControllerRoute("default", "{controller}/{action}/{id?}");
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        var endpoint = Assert.Single(((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints),
            candidate => candidate.Metadata.GetMetadata<TestActionMetadataAttribute>() is not null);
        Assert.NotNull(endpoint.Metadata.GetMetadata<TestFilterAttribute>());
        Assert.NotNull(endpoint.Metadata.GetMetadata<TestActionMetadataAttribute>());

        Assert.Equal("42", await client.GetStringAsync("/typed/42", TestContext.Current.CancellationToken));
        using var head = new HttpRequestMessage(HttpMethod.Head, "/typed/42");
        using var headResponse = await client.SendAsync(head, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, headResponse.StatusCode);
        Assert.Equal("yes", Assert.Single(headResponse.Headers.GetValues("X-Filtered")));
        using var wrongMethod = await client.PostAsync("/typed/42", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);
        using var hidden = await client.GetAsync("/values/hidden", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task TypedRoutes_BindOptionalAndBodyAndValidateModel()
    {
        var builder = Application.Configure([]).WithRoutes<BindingRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        await using var app = builder.Build();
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
        Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);
    }

    [Fact]
    public async Task MultipleRoutesForAction_WithSameParameters_BothWork()
    {
        var builder = Application.Configure([]).WithRoutes<MultipleRoutes>();
        builder.NativeBuilder.WebHost.UseTestServer();
        await using var app = builder.Build();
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
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

        Assert.Equal("23", await client.GetStringAsync("/async/23", TestContext.Current.CancellationToken));
        Assert.Equal("text:abc", await client.GetStringAsync("/text/abc", TestContext.Current.CancellationToken));
        using var response = await client.GetAsync("/void", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public void Router_InvalidExpression_ThrowsWithoutHost()
    {
        var router = new Router();
        Assert.Throws<ArgumentException>(() =>
            router.GetAction<ValuesController, IActionResult>("/invalid", controller => controller.Show(1).ToString() == "" ? controller.Show(1) : controller.Show(2)));
    }

    [Fact]
    public void Router_DelegateAndActionRegistrations_SelectSeparateMethods()
    {
        var router = new Router();

        Assert.NotNull(router.Get("/delegate", (int id) => id));
        Assert.NotNull(router.GetAction<ValuesController, IActionResult>("/action/{id}", controller => controller.Show(default(int))));
        Assert.NotNull(router.GetAction<ValuesController>("/void", controller => controller.NoContentAction()));
    }

    [Theory]
    [InlineData("/[controller]")]
    [InlineData("/[action]")]
    public void Router_ReplacementToken_Throws(string pattern)
    {
        var router = new Router();
        Assert.Throws<InvalidOperationException>(() => router.Get(pattern, () => "value"));
        Assert.Throws<InvalidOperationException>(() => router.Get("/value", () => "value").Name(pattern));
    }

    [Fact]
    public async Task Build_FreezesRegistrations()
    {
        var holder = new RouteHolder();
        var builder = Application.Configure([]).WithRoutes<CapturedRoutes>();
        builder.NativeBuilder.Services.AddSingleton(holder);
        await using var app = builder.Build();
        Assert.Throws<InvalidOperationException>(() => holder.Router!.Get("/late", () => "late"));
        Assert.Throws<InvalidOperationException>(() => holder.Registration!.Name("late"));
    }

    [Fact]
    public void EarlyDiscovery_Throws()
    {
        var builder = Application.Configure([]).WithRoutes<DiscoveryRoutes>();
        var error = Assert.Throws<InvalidOperationException>(() => builder.Build());
        Assert.Contains("before route definitions", error.Message);
    }

    [Theory]
    [InlineData(typeof(DuplicateNames), typeof(InvalidOperationException))]
    [InlineData(typeof(UndiscoveredRoutes), typeof(InvalidOperationException))]
    [InlineData(typeof(AttributeRoutes), typeof(InvalidOperationException))]
    [InlineData(typeof(ControllerConstraintRoutes), typeof(InvalidOperationException))]
    [InlineData(typeof(InvalidExpressionRoutes), typeof(ArgumentException))]
    [InlineData(typeof(MismatchedParameterRoutes), typeof(InvalidOperationException))]
    public void Build_InvalidRoutes_Throws(Type definition, Type exceptionType)
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton(typeof(IRouteDefinition), definition);
        var error = Record.Exception(() => builder.Build());
        Assert.IsType(exceptionType, error);
    }

    [Fact]
    public void Build_ChangeProvider_Throws()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton<IActionDescriptorChangeProvider, ChangeProvider>();
        var error = Assert.Throws<InvalidOperationException>(() => builder.Build());
        Assert.Contains("change providers", error.Message);
    }

    [Fact]
    public void Build_AlteredModel_Throws()
    {
        var builder = Application.Configure([]).WithRoutes<MvcRoutes>();
        builder.NativeBuilder.Services.AddControllers(options => options.Conventions.Add(new ChangeRouteConvention()));
        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public void Build_SuppressedMatching_Throws()
    {
        var builder = Application.Configure([]).WithRoutes<MvcRoutes>();
        builder.NativeBuilder.Services.AddControllers(options => options.Conventions.Add(new SuppressMatchingConvention()));
        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public async Task SeparateHosts_KeepRoutesIsolated()
    {
        var first = Application.Configure([]).WithRoutes<MvcRoutes>();
        var second = Application.Configure([]).WithRoutes<BindingRoutes>();
        first.NativeBuilder.WebHost.UseTestServer();
        second.NativeBuilder.WebHost.UseTestServer();
        var hosts = await Task.WhenAll(Task.Run(first.Build, TestContext.Current.CancellationToken),
            Task.Run(second.Build, TestContext.Current.CancellationToken));
        await using var app1 = hosts[0];
        await using var app2 = hosts[1];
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
        public void Map(Router routes) => routes.GetAction<ValuesController, IActionResult>("/typed/{id}", controller => controller.Show(default(int)));
    }

    public sealed class RouteHolder
    {
        public Router? Router { get; set; }
        public RouteRegistration? Registration { get; set; }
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
            routes.GetAction<ValuesController, IActionResult>("/optional/{id?}", controller => controller.Optional(default));
            routes.GetAction<ValuesController, IActionResult>("/body", controller => controller.Body(default!));
        }
    }

    public sealed class AsyncRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.GetAction<ValuesController, Task<IActionResult>>("/async/{id}", controller => controller.Async(ThrowPlaceholder()));
            routes.GetAction<ValuesController>("/void", controller => controller.NoContentAction());
            routes.GetAction<ValuesController, IActionResult>("/text/{value}", controller => controller.Show(default(string)!));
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
            routes.Get("/one", () => "one").Name("same");
            routes.Get("/two", () => "two").Name("same");
        }
    }

    public sealed class UndiscoveredRoutes : IRouteDefinition
    {
        public void Map(Router routes) => routes.GetAction<ValuesController, IActionResult>("/hidden", controller => controller.NotAnAction());
    }

    public sealed class AttributeRoutes : IRouteDefinition
    {
        public void Map(Router routes) => routes.GetAction<AttributedController, IActionResult>("/attribute", controller => controller.Show());
    }

    public sealed class ControllerConstraintRoutes : IRouteDefinition
    {
        public void Map(Router routes) => routes.GetAction<ConstrainedController, IActionResult>("/constrained", controller => controller.Show());
    }

    public sealed class InvalidExpressionRoutes : IRouteDefinition
    {
        public void Map(Router routes)
            => routes.GetAction<ValuesController, IActionResult>("/invalid", controller => controller.Show(1).ToString() == "" ? controller.Show(1) : controller.Show(2));
    }

    public sealed class MismatchedParameterRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.GetAction<ValuesController, IActionResult>("/first/{id}", controller => controller.Show(default(int)));
            routes.GetAction<ValuesController, IActionResult>("/second/{other}", controller => controller.Show(default(int)));
        }
    }

    public sealed class MultipleRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.GetAction<ValuesController, IActionResult>("/first/{id}", controller => controller.Show(default(int)));
            routes.GetAction<ValuesController, IActionResult>("/second/{id}", controller => controller.Show(default(int)));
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

[ApiController]
[TestFilter]
public sealed class ValuesController : ControllerBase
{
    [TestActionMetadata]
    public IActionResult Show([FromRoute(Name = "id")] int value) => Ok(value.ToString(CultureInfo.InvariantCulture));

    public IActionResult Show(string value) => Ok("text:" + value);

    public IActionResult Hidden() => Ok("hidden");

    [NonAction]
    public IActionResult NotAnAction() => Ok();

    public IActionResult Optional(int id = 7) => Ok(id.ToString(CultureInfo.InvariantCulture));

    public IActionResult Body([FromBody] BodyInput input) => Ok(input);

    public Task<IActionResult> Async(int id) => Task.FromResult<IActionResult>(Ok(id.ToString(CultureInfo.InvariantCulture)));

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
public sealed class AttributedController : ControllerBase
{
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
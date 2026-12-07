using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class RouteDefinitionTests
{
    [Fact]
    public void WithRoutes_DuplicateType_ThrowsWithoutChangingDescriptor()
    {
        var builder = Application.Configure([]).WithRoutes<FirstDefinition>();
        var services = builder.NativeBuilder.Services;
        var original = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IRouteDefinition));

        var error = Assert.Throws<InvalidOperationException>(() => builder.WithRoutes<FirstDefinition>());

        Assert.Contains(typeof(FirstDefinition).FullName!, error.Message);
        Assert.Same(original, Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IRouteDefinition)));
        Assert.Equal(ServiceLifetime.Singleton, original.Lifetime);
        Assert.Equal(typeof(FirstDefinition), original.ImplementationType);
    }

    [Fact]
    public async Task Build_DistinctDefinitions_MapsInRegistrationOrder()
    {
        var builder = Application.Configure([]).WithRoutes<FirstDefinition>().WithRoutes<SecondDefinition>();
        builder.NativeBuilder.Services.AddSingleton<List<string>>();
        await using var app = builder.Build();

        Assert.Equal(["first", "second"], app.Services.GetRequiredService<List<string>>());
    }

    [Fact]
    public async Task Build_OneDefinition_MapsIt()
    {
        var builder = Application.Configure([]).WithRoutes<FirstDefinition>();
        builder.NativeBuilder.Services.AddSingleton<List<string>>();
        await using var app = builder.Build();

        Assert.Equal(["first"], app.Services.GetRequiredService<List<string>>());
    }

    [Fact]
    public void Build_MappingThrows_PropagatesOriginalException()
    {
        var builder = Application.Configure([]).WithRoutes<ThrowingDefinition>();

        var error = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.Same(ThrowingDefinition.Error, error);
    }

    [Fact]
    public void Build_DependencyResolutionFails_PropagatesException()
    {
        var builder = Application.Configure([]).WithRoutes<FirstDefinition>();

        var error = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.Contains(typeof(List<string>).ToString(), error.Message);
    }

    [Fact]
    public async Task Build_NativeEndpoint_UsesMiddlewareMetadataAndScopedService()
    {
        var builder = Application.Configure([]).WithRoutes<HttpDefinition>();
        builder.NativeBuilder.WebHost.UseTestServer();
        builder.NativeBuilder.Services.AddScoped<MessageService>();
        await using var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.Append("X-Test-Middleware", "executed");
            await next(context);
        });
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

        using var response = await client.GetAsync("/api/message", TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
        Assert.Equal("scoped response", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("executed", Assert.Single(response.Headers.GetValues("X-Test-Middleware")));
        var endpoint = Assert.Single(((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints));
        Assert.Equal("message", endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName);
        Assert.Equal("native metadata", endpoint.Metadata.GetMetadata<TestMetadata>()?.Value);
    }

    public sealed class FirstDefinition(List<string> calls) : IRouteDefinition
    {
        public void Map(IEndpointRouteBuilder routes) => calls.Add("first");
    }

    public sealed class SecondDefinition(List<string> calls) : IRouteDefinition
    {
        public void Map(IEndpointRouteBuilder routes) => calls.Add("second");
    }

    public sealed class ThrowingDefinition : IRouteDefinition
    {
        public static InvalidOperationException Error { get; } = new("mapping failed");

        public void Map(IEndpointRouteBuilder routes) => throw Error;
    }

    public sealed class MessageService
    {
        public string Message => "scoped response";
    }

    public sealed record TestMetadata(string Value);

    public sealed class HttpDefinition : IRouteDefinition
    {
        public void Map(IEndpointRouteBuilder routes)
        {
            routes.MapGroup("/api")
                .MapGet("/message", (MessageService service) => service.Message)
                .WithName("message")
                .WithMetadata(new TestMetadata("native metadata"));
        }
    }
}

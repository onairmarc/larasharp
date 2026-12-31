using LaraSharp.ExampleApp.Http.Controllers;
using LaraSharp.ExampleApp.Http.Middleware;
using LaraSharp.ExampleApp.Routes;
using LaraSharp.Foundation;
using LaraSharp.Routing;
using LaraSharp.Tests;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

[assembly: TestRegistry]

namespace LaraSharp.Tests;

internal sealed class TestRegistryAttribute : GeneratedServiceRegistryAttribute
{
    public override void Register(IServiceCollection services)
    {
        var probe = services.FirstOrDefault(descriptor => descriptor.ServiceType == typeof(RegistryProbe))?.ImplementationInstance as RegistryProbe;

        if (probe is null)
        {
            return;
        }

        probe.Calls++;

        if (probe.Throw)
        {
            throw new InvalidOperationException("registry failure");
        }

        services.AddScoped<RegistryService>();
    }
}

public sealed class RegistryProbe
{
    public int Calls { get; set; }
    public bool Throw { get; init; }
    public bool Mapped { get; set; }
}

public sealed class RegistryService
{
    public Guid Id { get; } = Guid.NewGuid();
}

public class GeneratedServiceRegistrationTests
{
    [Fact]
    public async Task Build_NoRouteDefinitions_DoesNotInvokeRegistry()
    {
        var probe = new RegistryProbe();
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton(probe);

        await using var app = await builder.BuildAsync();

        Assert.Equal(0, probe.Calls);
        Assert.DoesNotContain(builder.NativeBuilder.Services, descriptor => descriptor.ServiceType == typeof(RegistryService));
    }

    [Fact]
    public async Task Build_TwoDefinitionsInAssembly_InvokesRegistryOnce()
    {
        var probe = new RegistryProbe();
        var builder = Application.Configure([]).WithRoutes<FirstRoutes>("/first").WithRoutes<SecondRoutes>("/second");

        builder.NativeBuilder.Services.AddSingleton(probe);

        await using var app = await builder.BuildAsync();

        Assert.Equal(1, probe.Calls);
        Assert.True(probe.Mapped);
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(builder.NativeBuilder.Services, item => item.ServiceType == typeof(RegistryService)).Lifetime);
    }

    [Fact]
    public async Task Build_AssemblyWithMultipleRegistries_InvokesEachOnce()
    {
        const string source = """
                              using LaraSharp.Foundation;
                              using LaraSharp.Routing;
                              using Microsoft.Extensions.DependencyInjection;
                              [assembly: FirstRegistry]
                              [assembly: SecondRegistry]
                              public sealed class FirstService {}
                              public sealed class SecondService {}
                              public sealed class FirstRegistryAttribute : GeneratedServiceRegistryAttribute
                              {
                                  public override void Register(IServiceCollection services) => services.AddSingleton<FirstService>();
                              }
                              public sealed class SecondRegistryAttribute : GeneratedServiceRegistryAttribute
                              {
                                  public override void Register(IServiceCollection services) => services.AddSingleton<SecondService>();
                              }
                              public sealed class FirstRoutes : IRouteDefinition
                              {
                                  public void Map(Router routes) {}
                              }
                              public sealed class SecondRoutes : IRouteDefinition
                              {
                                  public void Map(Router routes) {}
                              }
                              """;
        var assembly = ServiceRegistryCompilation.LoadAssembly(source, true);
        var builder = Application.Configure([]);
        var withRoutes = typeof(ApplicationBuilder).GetMethod(nameof(ApplicationBuilder.WithRoutes))!;
        withRoutes.MakeGenericMethod(assembly.GetType("FirstRoutes")!).Invoke(builder, [""]);
        withRoutes.MakeGenericMethod(assembly.GetType("SecondRoutes")!).Invoke(builder, [""]);

        await using var app = await builder.BuildAsync();

        Assert.Single(builder.NativeBuilder.Services, item => item.ServiceType == assembly.GetType("FirstService"));
        Assert.Single(builder.NativeBuilder.Services, item => item.ServiceType == assembly.GetType("SecondService"));
    }

    [Fact]
    public async Task Build_RegistryThrows_DoesNotBuildOrMap()
    {
        var probe = new RegistryProbe { Throw = true };
        var builder = Application.Configure([]).WithRoutes<FirstRoutes>();

        builder.NativeBuilder.Services.AddSingleton(probe);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(builder.BuildAsync);

        Assert.Equal("registry failure", error.Message);
        Assert.Equal(1, probe.Calls);
        Assert.False(probe.Mapped);

        builder.NativeBuilder.Services.AddSingleton(new object());
    }

    [Fact]
    public async Task Build_TwoAssemblies_RegistersEachAndPreservesExplicitServices()
    {
        var probe = new RegistryProbe();
        var middleware = new ExampleMiddleware();
        var controller = new UsersController();
        var builder = Application.Configure([]);

        builder.NativeBuilder.Services.AddSingleton(middleware);
        builder.WithRoutes<FirstRoutes>().WithRoutes<ApiRoutes>();
        builder.NativeBuilder.Services.AddSingleton(probe);
        builder.NativeBuilder.Services.AddSingleton(_ => controller);

        await using var app = await builder.BuildAsync();

        Assert.Equal(1, probe.Calls);
        Assert.Same(middleware, app.NativeApp.Services.GetRequiredService<ExampleMiddleware>());
        Assert.Same(controller, app.NativeApp.Services.GetRequiredService<UsersController>());
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(builder.NativeBuilder.Services, item => item.ServiceType == typeof(ExampleMiddleware)).Lifetime);
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(builder.NativeBuilder.Services, item => item.ServiceType == typeof(UsersController)).Lifetime);
    }

    [Fact]
    public async Task Build_IndependentBuilders_KeepRegistriesIndependent()
    {
        var firstProbe = new RegistryProbe();
        var secondProbe = new RegistryProbe();
        var first = Application.Configure([]).WithRoutes<FirstRoutes>();
        var second = Application.Configure([]).WithRoutes<FirstRoutes>();

        first.NativeBuilder.Services.AddSingleton(firstProbe);
        second.NativeBuilder.Services.AddSingleton(secondProbe);

        var hosts = await Task.WhenAll(Task.Run(first.BuildAsync, TestContext.Current.CancellationToken),
            Task.Run(second.BuildAsync, TestContext.Current.CancellationToken));

        await using var firstApp = hosts[0];
        await using var secondApp = hosts[1];

        Assert.Equal(1, firstProbe.Calls);
        Assert.Equal(1, secondProbe.Calls);
    }

    [Fact]
    public async Task Build_KeyedRegistration_KeepsUnkeyedScopedDefault()
    {
        var keyed = new UsersController();
        var builder = Application.Configure([]).WithRoutes<ApiRoutes>();

        builder.NativeBuilder.Services.AddKeyedSingleton("key", keyed);

        await using var app = await builder.BuildAsync();

        Assert.Same(keyed, app.NativeApp.Services.GetRequiredKeyedService<UsersController>("key"));

        using var first = app.NativeApp.Services.CreateScope();
        using var second = app.NativeApp.Services.CreateScope();

        var instance = first.ServiceProvider.GetRequiredService<UsersController>();

        Assert.Same(instance, first.ServiceProvider.GetRequiredService<UsersController>());
        Assert.NotSame(instance, second.ServiceProvider.GetRequiredService<UsersController>());
        Assert.NotSame(keyed, instance);
    }

    [Fact]
    public async Task GeneratedServices_RequestScope_IsSharedAndChangesAcrossRequests()
    {
        const string source = """
                              using LaraSharp.Routing;
                              using Microsoft.AspNetCore.Http;
                              using Microsoft.Extensions.DependencyInjection;
                              [LaraSharp.Http.Controller]
                              public sealed class ScopeController
                              {
                                  public System.Guid Id { get; } = System.Guid.NewGuid();
                              }
                              public sealed class ExternalRoutes : IRouteDefinition
                              {
                                  public void Map(Router routes) => routes.Get("/scope", (ScopeController item, HttpContext context) =>
                                      $"{item.Id}:{context.RequestServices.GetRequiredService<ScopeController>().Id}");
                              }
                              """;
        var assembly = ServiceRegistryCompilation.LoadAssembly(source, true);
        var builder = Application.Configure([]);

        typeof(ApplicationBuilder).GetMethod(nameof(ApplicationBuilder.WithRoutes))!
            .MakeGenericMethod(assembly.GetType("ExternalRoutes")!).Invoke(builder, [""]);

        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = await builder.BuildAsync();
        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.NativeApp.GetTestClient();

        var first = await client.GetStringAsync("/scope", TestContext.Current.CancellationToken);
        var second = await client.GetStringAsync("/scope", TestContext.Current.CancellationToken);
        var ids = first.Split(':');

        Assert.Equal(ids[0], ids[1]);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task Build_AssemblyWithoutRegistry_UsesExplicitServices()
    {
        const string source = """
                              public sealed class ExternalRoutes : LaraSharp.Routing.IRouteDefinition
                              {
                                  public void Map(LaraSharp.Routing.Router routes) {}
                              }
                              """;

        var assembly = ServiceRegistryCompilation.LoadAssembly(source, false);
        var builder = Application.Configure([]);

        builder.NativeBuilder.Services.AddSingleton(new RegistryService());

        typeof(ApplicationBuilder).GetMethod(nameof(ApplicationBuilder.WithRoutes))!
            .MakeGenericMethod(assembly.GetType("ExternalRoutes")!).Invoke(builder, [""]);

        await using var app = await builder.BuildAsync();

        Assert.Single(builder.NativeBuilder.Services, descriptor => descriptor.ServiceType == typeof(RegistryService));
    }

    [Fact]
    public async Task GeneratedMiddleware_MissingDependency_PropagatesNativeFailure()
    {
        const string source = """
                              using LaraSharp.Routing;
                              using Microsoft.AspNetCore.Http;
                              using System.Threading.Tasks;
                              public sealed class MissingDependency {}
                              public sealed class MissingMiddleware(MissingDependency dependency) : IMiddleware
                              {
                                  public Task InvokeAsync(HttpContext context, RequestDelegate next) => next(context);
                              }
                              public sealed class ExternalRoutes : IRouteDefinition
                              {
                                  public void Map(Router routes) =>
                                      routes.Prefix("/missing").WithMiddleware<MissingMiddleware>().Group(group => group.Get("", () => "ok"));
                              }
                              """;

        var assembly = ServiceRegistryCompilation.LoadAssembly(source, true);
        var builder = Application.Configure([]);

        typeof(ApplicationBuilder).GetMethod(nameof(ApplicationBuilder.WithRoutes))!
            .MakeGenericMethod(assembly.GetType("ExternalRoutes")!).Invoke(builder, [""]);

        builder.NativeBuilder.WebHost.UseTestServer();

        await using var app = await builder.BuildAsync();

        await app.NativeApp.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.NativeApp.GetTestClient();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("/missing", TestContext.Current.CancellationToken));

        Assert.Contains("MissingDependency", error.Message);
    }

    public sealed class FirstRoutes(RegistryProbe probe) : IRouteDefinition
    {
        public void Map(Router routes)
            => probe.Mapped = true;
    }

    public sealed class SecondRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
        }
    }
}
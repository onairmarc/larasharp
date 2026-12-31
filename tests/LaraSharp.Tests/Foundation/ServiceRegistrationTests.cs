using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests;

public class ServiceRegistrationTests
{
    [Theory]
    [InlineData(ServiceLifetime.Singleton)]
    [InlineData(ServiceLifetime.Scoped)]
    [InlineData(ServiceLifetime.Transient)]
    public async Task Registration_ConcreteService_UsesRequestedLifetime(ServiceLifetime lifetime)
    {
        var builder = Application.Configure([]);

        var result = lifetime switch
        {
            ServiceLifetime.Singleton => builder.AddSingleton<Registration>(),
            ServiceLifetime.Scoped => builder.AddScoped<Registration>(),
            ServiceLifetime.Transient => builder.AddTransient<Registration>(),
            _ => throw new ArgumentOutOfRangeException(nameof(lifetime))
        };

        Assert.Same(builder, result);
        var descriptor = Assert.Single(builder.NativeBuilder.Services, d => d.ServiceType == typeof(Registration));
        Assert.Equal(lifetime, descriptor.Lifetime);

        await using var app = await builder.BuildAsync();
        using var scope = app.NativeApp.Services.CreateScope();
        var first = scope.ServiceProvider.GetRequiredService<Registration>();
        var second = scope.ServiceProvider.GetRequiredService<Registration>();

        Assert.Equal(lifetime != ServiceLifetime.Transient, ReferenceEquals(first, second));

        using var otherScope = app.NativeApp.Services.CreateScope();
        Assert.Equal(lifetime == ServiceLifetime.Singleton, ReferenceEquals(first, otherScope.ServiceProvider.GetRequiredService<Registration>()));
    }

    [Theory]
    [InlineData(ServiceLifetime.Singleton)]
    [InlineData(ServiceLifetime.Scoped)]
    [InlineData(ServiceLifetime.Transient)]
    public async Task Registration_Overloads_PreserveNativeLifetimeAndFluentBuilder(ServiceLifetime lifetime)
    {
        var builder = Application.Configure([]);

        var result = lifetime switch
        {
            ServiceLifetime.Singleton => builder.AddSingleton<IRegistration, Registration>(),
            ServiceLifetime.Scoped => builder.AddScoped<IRegistration, Registration>(),
            ServiceLifetime.Transient => builder.AddTransient<IRegistration, Registration>(),
            _ => throw new ArgumentOutOfRangeException(nameof(lifetime))
        };

        Assert.Same(builder, result);
        var descriptor = Assert.Single(builder.NativeBuilder.Services, d => d.ServiceType == typeof(IRegistration));
        Assert.Equal(lifetime, descriptor.Lifetime);
        Assert.Equal(typeof(Registration), descriptor.ImplementationType);

        await using var app = await builder.BuildAsync();
        using var scope = app.NativeApp.Services.CreateScope();

        var first = scope.ServiceProvider.GetRequiredService<IRegistration>();
        var second = scope.ServiceProvider.GetRequiredService<IRegistration>();
        Assert.Equal(lifetime != ServiceLifetime.Transient, ReferenceEquals(first, second));

        using var otherScope = app.NativeApp.Services.CreateScope();
        Assert.Equal(lifetime == ServiceLifetime.Singleton, ReferenceEquals(first, otherScope.ServiceProvider.GetRequiredService<IRegistration>()));
    }

    public interface IRegistration;

    public sealed class Registration : IRegistration;
}
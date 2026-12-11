using Laravel.Database;
using Laravel.ExampleApp.Database.Migrations;
using Laravel.ExamplePackage;
using Laravel.ExamplePackage.Database.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class PackageMigrationRegistrationTests
{
    [Fact]
    public async Task AddPackageMigrations_WithoutDatabase_BuildsWithoutRunner()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddPackageMigrations("example", typeof(ValidMigration));

        await using var app = await builder.BuildAsync();

        Assert.Null(app.NativeApp.Services.GetService<MigrationCoordinator>());
    }

    [Fact]
    public void AddPackageMigrations_DefaultAndExplicitSameIdentity_AreIdempotent()
    {
        var services = new ServiceCollection();
        var expectedId = typeof(ValidMigration).Assembly.GetName().Name!.ToLowerInvariant();

        services.AddPackageMigrations(typeof(ValidMigration));
        services.AddPackageMigrations(expectedId, typeof(ValidMigration));

        var registration = Assert.IsType<MigrationPackageRegistration>(
            Assert.Single(services, descriptor => descriptor.ServiceType == typeof(MigrationPackageRegistration)).ImplementationInstance);
        Assert.Equal(expectedId, registration.PackageId);
    }

    [Fact]
    public void AddPackageMigrations_MixedAssemblies_RequiresExplicitIdentity()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(() => services.AddPackageMigrations(typeof(ValidMigration), typeof(CreateItems)));
        Assert.Empty(services);
        services.AddPackageMigrations("mixed-package", typeof(ValidMigration), typeof(CreateItems));

        Assert.Single(services);
    }

    [Fact]
    public void AddPackageMigrations_ConflictingRegistrations_RejectsChanges()
    {
        var services = new ServiceCollection();
        services.AddPackageMigrations("example", typeof(ValidMigration));

        Assert.Throws<InvalidOperationException>(() => services.AddPackageMigrations("example", typeof(CreateItems)));
        Assert.Throws<InvalidOperationException>(() => services.AddPackageMigrations("other", typeof(ValidMigration)));
        Assert.Throws<ArgumentException>(() => services.AddPackageMigrations("application", typeof(CreateItems)));

        Assert.Single(services);
    }

    [Fact]
    public void WithPackageMigrations_ProviderType_RegistersThatPackageAssembly()
    {
        var builder = Application.Configure([]);

        builder.WithPackageMigrations<ExamplePackageServiceProvider>();

        var package = Assert.IsType<MigrationPackageRegistration>(
            Assert.Single(builder.NativeBuilder.Services,
                descriptor => descriptor.ServiceType == typeof(MigrationPackageRegistration)).ImplementationInstance);
        Assert.Equal("laravel.examplepackage", package.PackageId);
        Assert.Equal([typeof(CreatePackageWidgets)], package.MigrationTypes);
        var sources = Assert.IsType<MigrationSourceRegistration>(
            Assert.Single(builder.NativeBuilder.Services,
                descriptor => descriptor.ServiceType == typeof(MigrationSourceRegistration)).ImplementationInstance);
        Assert.Equal(20261211002, Assert.Single(sources.Sources).Version);
    }

    [Fact]
    public void WithPackageMigrations_SeveralPackages_RegistersEachProviderAssembly()
    {
        var builder = Application.Configure([]);

        builder.WithPackageMigrations<ExamplePackageServiceProvider>();
        builder.WithPackageMigrations<ExampleApp.Providers.ExampleServiceProvider>();

        var packages = builder.NativeBuilder.Services
            .Where(descriptor => descriptor.ServiceType == typeof(MigrationPackageRegistration))
            .Select(descriptor => (MigrationPackageRegistration)descriptor.ImplementationInstance!)
            .ToArray();
        Assert.Equal(new[] { "laravel.exampleapp", "laravel.examplepackage" }, packages.Select(package => package.PackageId).Order());
    }

    [Fact]
    public void WithPackageMigrations_InsideProvider_RegistersThatProviderPackage()
    {
        var builder = Application.Configure([]).WithProvider<ExamplePackageServiceProvider>();

        var package = Assert.IsType<MigrationPackageRegistration>(
            Assert.Single(builder.NativeBuilder.Services,
                descriptor => descriptor.ServiceType == typeof(MigrationPackageRegistration)).ImplementationInstance);
        Assert.Equal("laravel.examplepackage", package.PackageId);
        Assert.Equal([typeof(CreatePackageWidgets)], package.MigrationTypes);
    }

    [Fact]
    public void WithPackageMigrations_OutsideProvider_Throws()
    {
        var builder = Application.Configure([]);

        Assert.Throws<InvalidOperationException>(() => builder.WithPackageMigrations());
        Assert.DoesNotContain(builder.NativeBuilder.Services, descriptor => descriptor.ServiceType == typeof(MigrationPackageRegistration));
    }

    [Fact]
    public void AddPackageMigrations_ValidMigration_RegistersDescriptor()
    {
        var services = new ServiceCollection();

        services.AddPackageMigrations("example", typeof(ValidMigration));

        var registration = Assert.IsType<MigrationPackageRegistration>(
            Assert.Single(services, descriptor => descriptor.ServiceType == typeof(MigrationPackageRegistration)).ImplementationInstance);
        Assert.Equal("example", registration.PackageId);
        Assert.Equal([typeof(ValidMigration)], registration.MigrationTypes);
    }

    [Theory]
    [InlineData(typeof(string))]
    [InlineData(typeof(AbstractMigration))]
    [InlineData(typeof(GenericMigration<>))]
    [InlineData(null)]
    public void AddPackageMigrations_InvalidType_ThrowsBeforeRegistration(Type? type)
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(() => services.AddPackageMigrations("example", [type!]));
        Assert.Empty(services);
    }

    [Fact]
    public void AddPackageMigrations_EmptySet_ThrowsBeforeRegistration()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(() => services.AddPackageMigrations("example"));
        Assert.Empty(services);
    }

    [Fact]
    public void AddPackageMigrationSources_IdenticalAndConflictingDescriptors_ValidateBeforeRegistration()
    {
        var services = new ServiceCollection();
        var assembly = typeof(ValidMigration).Assembly;
        var source = new MigrationSource(1, assembly, "first.cs.txt");

        services.AddPackageMigrationSources("example", source, source);
        services.AddPackageMigrationSources("example", source);

        Assert.Throws<InvalidOperationException>(() => services.AddPackageMigrationSources("example",
            source, new MigrationSource(1, assembly, "other.cs.txt")));
        Assert.Throws<InvalidOperationException>(() => services.AddPackageMigrationSources("other",
            source, new MigrationSource(2, assembly, "first.cs.txt")));
        Assert.Single(services);
    }

    public sealed class ValidMigration : Migration
    {
        public override void Up(MigrationOperations operations) { }

        public override void Down(MigrationOperations operations) { }
    }

    public abstract class AbstractMigration : Migration;

    public sealed class GenericMigration<T> : Migration
    {
        public override void Up(MigrationOperations operations) { }

        public override void Down(MigrationOperations operations) { }
    }
}

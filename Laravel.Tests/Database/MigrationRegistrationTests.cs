using Laravel.Database.Migrations;
using Laravel.Database.Schemas;
using Laravel.Foundation;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ServiceProvider = Laravel.Foundation.ServiceProvider;

namespace Laravel.Tests.Database;

public class MigrationRegistrationTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Registration_BlankName_Throws(string? name)
        => Assert.ThrowsAny<ArgumentException>(() => new MigrationRegistration(name!, () => new TestMigration()));

    [Fact]
    public void Registration_NullFactoryOrResult_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new MigrationRegistration("one", null!));
        var registration = new MigrationRegistration("one", () => null!);
        Assert.Contains("one", Assert.Throws<InvalidOperationException>(registration.CreateMigration).Message);
    }

    [Fact]
    public void Catalog_InvalidEntries_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new MigrationCatalog(null!));
        Assert.Throws<ArgumentException>(() => new MigrationCatalog([null!]));
        var registration = new MigrationRegistration("one", () => new TestMigration());
        Assert.Contains("one", Assert.Throws<ArgumentException>(() => new MigrationCatalog([registration, registration])).Message);
    }

    [Fact]
    public void Catalog_ValidEntries_SnapshotsAndSortsOrdinally()
    {
        var entries = new List<MigrationRegistration>
        {
            new("a", () => new TestMigration()),
            new("A", () => new TestMigration())
        };
        var catalog = new MigrationCatalog(entries);
        entries.Clear();

        Assert.Equal(["A", "a"], catalog.Registrations.Select(entry => entry.Name));
        Assert.NotSame(catalog.Registrations[0].CreateMigration(), catalog.Registrations[0].CreateMigration());
    }

    [Fact]
    public async Task WithMigrations_ApplicationAndSelectedProvider_SnapshotWithoutDatabase()
    {
        var entries = new List<MigrationRegistration> { new("z", () => new TestMigration()) };
        var builder = Application.Configure([]).WithMigrations(entries).WithProvider<MigrationProvider>()
            .WithMigrations([new("A", () => new TestMigration())]);
        entries.Clear();
        await using var app = await builder.BuildAsync();
        await using var unselected = await Application.Configure([]).BuildAsync();

        Assert.Equal(["A", "package", "z"], app.NativeApp.Services.GetRequiredService<MigrationCatalog>().Registrations.Select(entry => entry.Name));
        Assert.Empty(unselected.NativeApp.Services.GetRequiredService<MigrationCatalog>().Registrations);
        Assert.Throws<InvalidOperationException>(() => builder.WithMigrations([]));
    }

    [Fact]
    public async Task WithMigrations_InvalidCall_DoesNotChangeExistingRegistrations()
    {
        var builder = Application.Configure([]).WithMigrations([new("one", () => new TestMigration())]);
        Assert.Throws<ArgumentNullException>(() => builder.WithMigrations(null!));
        Assert.Throws<ArgumentException>(() => builder.WithMigrations([new("two", () => new TestMigration()), new("one", () => new TestMigration())]));
        await using var app = await builder.BuildAsync();
        Assert.Equal("one", Assert.Single(app.NativeApp.Services.GetRequiredService<MigrationCatalog>().Registrations).Name);
    }

    [Fact]
    public void WithMigrations_ProviderFailure_PoisonsBuilder()
    {
        var builder = Application.Configure([]).WithMigrations([new("package", () => new TestMigration())]);
        Assert.Throws<InvalidOperationException>(() => builder.WithProvider<MigrationProvider>());
        Assert.Throws<InvalidOperationException>(() => builder.WithMigrations([]));
        Assert.Throws<InvalidOperationException>(() => { _ = builder.BuildAsync(); });
    }

    public sealed class MigrationProvider : ServiceProvider
    {
        public override void Register(ApplicationBuilder builder)
            => builder.WithMigrations([new("package", () => new TestMigration())]);
    }

    public sealed class TestMigration : Migration
    {
        protected override void Up(Schema schema)
        {
        }
    }
}

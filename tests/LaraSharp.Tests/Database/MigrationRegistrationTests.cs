using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using LaraSharp.Foundation;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ServiceProvider = LaraSharp.Foundation.ServiceProvider;

namespace LaraSharp.Tests.Database;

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
    public void Registry_InvalidEntries_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new MigrationRegistry(null!));
        Assert.Throws<ArgumentException>(() => new MigrationRegistry([null!]));
        var registration = new MigrationRegistration("one", () => new TestMigration());
        Assert.Contains("one", Assert.Throws<ArgumentException>(() => new MigrationRegistry([registration, registration])).Message);
    }

    [Fact]
    public void Registry_ValidEntries_SnapshotsAndSortsOrdinally()
    {
        var entries = new List<MigrationRegistration>
        {
            new("a", () => new TestMigration()),
            new("A", () => new TestMigration())
        };
        var registry = new MigrationRegistry(entries);
        entries.Clear();

        Assert.Equal(2, registry.Count);
        Assert.Empty(new MigrationRegistry([]));
        Assert.Equal(["A", "a"], registry.Registrations.Select(entry => entry.Name));
        Assert.NotSame(registry.Registrations[0].CreateMigration(), registry.Registrations[0].CreateMigration());
    }

    [Fact]
    public async Task WithMigrations_ApplicationAndSelectedProvider_SnapshotWithoutDatabase()
    {
        var entries = new List<MigrationRegistration> { new("z", () => new TestMigration()) };
        var builder = Application.Configure([])
            .WithMigrations(entries)
            .WithProvider<MigrationProvider>()
            .WithMigrations(new MigrationRegistration("a", () => new TestMigration()), new MigrationRegistration("A", () => new TestMigration()));
        entries.Clear();
        await using var app = await builder.BuildAsync();
        await using var unselected = await Application.Configure([]).BuildAsync();

        Assert.Equal(["A", "a", "package", "z"], app.NativeApp.Services.GetRequiredService<MigrationRegistry>().Registrations.Select(entry => entry.Name));
        Assert.Empty(unselected.NativeApp.Services.GetRequiredService<MigrationRegistry>().Registrations);
        Assert.Throws<InvalidOperationException>(() => builder.WithMigrations());
    }

    [Fact]
    public async Task WithMigrations_InvalidCall_DoesNotChangeExistingRegistrations()
    {
        var one = new MigrationRegistration("one", () => new TestMigration());
        var two = new MigrationRegistration("two", () => new TestMigration());
        var builder = Application.Configure([]).WithMigrations(one);
        Assert.Throws<ArgumentNullException>(() => builder.WithMigrations(null!));
        Assert.Throws<ArgumentException>(() => builder.WithMigrations(two, null!));
        Assert.Throws<ArgumentException>(() => builder.WithMigrations(two, two));
        Assert.Throws<ArgumentException>(() => builder.WithMigrations(two, one));
        await using var app = await builder.BuildAsync();
        Assert.Equal("one", Assert.Single(app.NativeApp.Services.GetRequiredService<MigrationRegistry>().Registrations).Name);
    }

    [Fact]
    public async Task WithMigrations_EnumerationFails_AllowsRetryOfEntireBatch()
    {
        var first = new MigrationRegistration("z", () => new TestMigration());
        var second = new MigrationRegistration("a", () => new TestMigration());
        var builder = Application.Configure([]).WithMigrations(first);
        var failure = new InvalidOperationException();
        var batch = Enumerable.Range(0, 2).Select(index => index == 0 ? second : throw failure);

        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => builder.WithMigrations(batch)));
        builder.WithMigrations(second);
        await using var app = await builder.BuildAsync();
        Assert.Equal(new[] { second, first }, app.NativeApp.Services.GetRequiredService<MigrationRegistry>().Registrations);
    }

    [Fact]
    public void WithMigrations_ProviderFailure_PoisonsBuilder()
    {
        var builder = Application.Configure([]).WithMigrations(new MigrationRegistration("package", () => new TestMigration()));
        Assert.Throws<InvalidOperationException>(() => builder.WithProvider<MigrationProvider>());
        Assert.Throws<InvalidOperationException>(() => builder.WithMigrations());
        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = builder.BuildAsync();
        });
    }

    public sealed class MigrationProvider : ServiceProvider
    {
        public override void Register(ApplicationBuilder builder)
            => builder.WithMigrations(new MigrationRegistry([new("package", () => new TestMigration())]));
    }

    public sealed class TestMigration : Migration
    {
        protected override void Up(Schema schema)
        {
        }
    }
}

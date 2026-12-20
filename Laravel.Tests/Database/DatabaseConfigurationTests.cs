using Laravel.Tests.TestSupport;
using Laravel.ExampleApp.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests.Database;

public class DatabaseConfigurationTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
{
    [Fact]
    public Task WithDatabase_ConfiguredMySql_ConnectsWithoutStartupMigrations()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var builder = Application.Configure([]);
            builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "mysql",
                ["Database:MySqlServerVersion"] = "8.0.0",
                ["ConnectionStrings:DefaultConnection"] = connectionString
            });
            builder.WithDatabase<MySqlFailureContext>();
            await using var app = await builder.BuildAsync();
            await using var scope = app.NativeApp.Services.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<MySqlFailureContext>();

            Assert.Equal("Pomelo.EntityFrameworkCore.MySql", context.Database.ProviderName);
            Assert.True(await context.Database.CanConnectAsync(TestContext.Current.CancellationToken));
            Assert.Equal(0, await context.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS Value FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'migrations'")
                .SingleAsync(TestContext.Current.CancellationToken));
        });

    [Fact]
    public Task WithDatabase_CommandLineConfiguration_UsesMySql()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            await using var app = await Application.Configure([
                "--Database:Provider=mysql",
                $"--ConnectionStrings:DefaultConnection={connectionString}"
            ]).WithDatabase<ExampleDbContext>(defaultConnectionString: "Data Source=example.db").BuildAsync();
            await using var scope = app.NativeApp.Services.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
            Assert.Equal("Pomelo.EntityFrameworkCore.MySql", context.Database.ProviderName);
            Assert.True(await context.Database.CanConnectAsync(TestContext.Current.CancellationToken));
        });

    [Fact]
    public async Task WithDatabase_ExplicitCallback_OverridesConfiguration()
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = "unknown"
        });
        builder.WithDatabase<MySqlFailureContext>(options => options.UseSqlite("Data Source=:memory:"));
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        Assert.Equal("Microsoft.EntityFrameworkCore.Sqlite", scope.ServiceProvider.GetRequiredService<MySqlFailureContext>().Database.ProviderName);
    }

    [Theory]
    [InlineData("mysql", null, "8.0.0")]
    [InlineData("mysql", "Server=localhost;Database=test", "invalid")]
    [InlineData("unknown", "Data Source=test.db", null)]
    public void WithDatabase_InvalidConfiguration_Throws(string provider, string? connectionString, string? version)
    {
        var builder = Application.Configure([]);
        builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider,
            ["Database:MySqlServerVersion"] = version,
            ["ConnectionStrings:DefaultConnection"] = connectionString
        });
        Assert.Throws<InvalidOperationException>(() => builder.WithDatabase<MySqlFailureContext>());
    }
}

using LaraSharp.Tests.TestSupport;
using LaraSharp.ExampleApp.Database;
using LaraSharp.Foundation;
using LaraSharp.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using System.Text.Json;
using Xunit;

namespace LaraSharp.Tests.Database;

public class DatabaseConfigurationTests
{
    [Fact]
    public async Task WithDatabase_DevelopmentSettings_UsesLocalConnection()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var connectionString = new MySqlConnectionStringBuilder { Server = "localhost", Database = "local_test" }.ConnectionString;
            var settings = new Dictionary<string, Dictionary<string, string>>
            {
                ["ConnectionStrings"] = new() { ["DefaultConnection"] = connectionString }
            };
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "appsettings.Development.json"),
                JsonSerializer.Serialize(settings), TestContext.Current.CancellationToken);
            var builder = Application.Configure(new ApplicationOptions([])
            {
                ContentRootPath = directory.FullName,
                EnvironmentName = "Development"
            });

            foreach (var source in builder.NativeBuilder.Configuration.Sources.OfType<EnvironmentVariablesConfigurationSource>().ToArray())
            {
                builder.NativeBuilder.Configuration.Sources.Remove(source);
            }

            builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Database:Provider"] = "mysql" });
            Assert.Equal(connectionString, builder.NativeBuilder.Configuration.GetConnectionString("DefaultConnection"));
            builder.WithDatabase<MySqlFailureContext>();

            await using var app = await builder.BuildAsync();
            await using var scope = app.NativeApp.Services.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<MySqlFailureContext>();
            var configured = new MySqlConnectionStringBuilder(context.Database.GetConnectionString() ?? throw new InvalidOperationException());
            Assert.Equal("localhost", configured.Server);
            Assert.Equal("local_test", configured.Database);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

}

public class MySqlDatabaseConfigurationTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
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

}

public class DatabaseConfigurationValidationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithDatabase_PublicSignatures_RegisterContext(bool withDefaultConnectionString)
    {
        var types = withDefaultConnectionString
            ? new[] { typeof(Action<DbContextOptionsBuilder>), typeof(Action<ModelOptions>), typeof(string) }
            : new[] { typeof(Action<DbContextOptionsBuilder>), typeof(Action<ModelOptions>) };
        var method = typeof(ApplicationBuilder).GetMethod(nameof(ApplicationBuilder.WithDatabase), types);
        Assert.NotNull(method);
        var builder = Application.Configure([]);
        Action<DbContextOptionsBuilder> configure = options => options.UseSqlite("Data Source=:memory:");
        object?[] arguments = withDefaultConnectionString ? [configure, null, "Data Source=unused.db"] : [configure, null];
        Assert.Same(builder, method.MakeGenericMethod(typeof(MySqlFailureContext)).Invoke(builder, arguments));
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        Assert.Equal("Microsoft.EntityFrameworkCore.Sqlite", scope.ServiceProvider.GetRequiredService<MySqlFailureContext>().Database.ProviderName);
    }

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
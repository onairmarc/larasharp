using LaraSharp.Auth;
using LaraSharp.Auth.Database.Migrations;
using LaraSharp.Database.Schemas;
using LaraSharp.Database.Migrations;
using LaraSharp.ExampleApp.Database;
using LaraSharp.ExampleApp.Database.Migrations;
using LaraSharp.ExampleApp.Models;
using LaraSharp.ExampleApp.Providers;
using LaraSharp.ExampleApp.Routes;
using LaraSharp.ExamplePackage.Database.Migrations;
using LaraSharp.ExamplePackage.Models;
using LaraSharp.ExamplePackage.Providers;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;
using Migration = LaraSharp.Database.Migrations.Migration;

namespace LaraSharp.Tests.Database;

public class ExampleMigrationIntegrationTests
{
    [Fact]
    public void ExampleMigrations_Registrations_UseClassOwnedNames()
    {
        Assert.Equal("202612190001_create_widgets", CreateWidgets.Registration.Name);
        Assert.IsType<CreateWidgets>(CreateWidgets.Registration.CreateMigration());
        Assert.Equal("202612190003_add_widget_description", AddWidgetDescription.Registration.Name);
        Assert.IsType<AddWidgetDescription>(AddWidgetDescription.Registration.CreateMigration());
        Assert.Equal("202612190002_create_package_notes", CreatePackageNotes.Registration.Name);
        Assert.IsType<CreatePackageNotes>(CreatePackageNotes.Registration.CreateMigration());
        Assert.Equal("202612190004_link_package_notes", LinkPackageNotes.Registration.Name);
        Assert.IsType<LinkPackageNotes>(LinkPackageNotes.Registration.CreateMigration());
        Assert.Equal("202612280001_create_users", CreateUsers.Registration.Name);
        Assert.IsType<CreateUsers>(CreateUsers.Registration.CreateMigration());
    }

}

public class ExampleMySqlMigrationIntegrationTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
{
    [Fact]
    public Task CreateUsers_MigratedDatabase_SupportsIdentityAndRollback()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var builder = Application.Configure([])
                .WithDatabase<ExampleDbContext>(
                    options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))),
                    ExampleDbContext.ConfigureModels)
                .WithAuthentication()
                .MigrateOnStartup()
                .WithRoutes<AccountRoutes>();

            var password = $"Test-{Guid.NewGuid()}!1";

            await using (var initial = await builder.BuildAsync())
            await using (var scope = initial.NativeApp.Services.CreateAsyncScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<ExampleDbContext>().Database;
                Assert.Equal("202612280001_create_users", await database.SqlQueryRaw<string>("SELECT migration AS Value FROM migrations").SingleAsync(token));
                var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
                var result = await users.CreateAsync(new User { Email = "Ada@example.com" }, password);
                Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(error => error.Code)));
                Assert.True((await users.CreateAsync(new User { Email = "grace@example.com" })).Succeeded);
            }

            await using var app = await Application.Configure([])
                .WithDatabase<ExampleDbContext>(
                    options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))),
                    ExampleDbContext.ConfigureModels)
                .WithAuthentication()
                .BuildAsync();
            await using var verification = app.NativeApp.Services.CreateAsyncScope();
            var runner = verification.ServiceProvider.GetRequiredService<MigrationRunner>();
            Assert.Equal(0, await runner.MigrateAsync(token));
            var manager = verification.ServiceProvider.GetRequiredService<UserManager<User>>();
            var saved = await manager.FindByEmailAsync("ada@example.com");
            Assert.NotNull(saved);
            Assert.True(saved.Id > 0);
            Assert.True(await manager.CheckPasswordAsync(saved, password));
            var context = verification.ServiceProvider.GetRequiredService<ExampleDbContext>();
            Assert.Null((await context.Set<User>().SingleAsync(user => user.Email == "grace@example.com", token)).PasswordHash);
            Assert.Equal(1, await context.Database.SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS Value FROM information_schema.statistics
                WHERE table_schema = DATABASE() AND table_name = 'users' AND column_name = 'normalized_email' AND non_unique = 0
                """).SingleAsync(token));

            Assert.Equal(1, await runner.RollbackAsync(token));
            Assert.Equal(0, await context.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS Value FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'users'").SingleAsync(token));
        });

    [Fact]
    public Task MixedMigrations_ApplyAndReverse_PreserveRowsAndShareHistory()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var builder = Application.Configure([])
                .WithDatabase<ExampleDbContext>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithMigrations(CreateWidgets.Registration, CreatePackageNotes.Registration);

            await using (var initial = await builder.BuildAsync())
            await using (var scope = initial.NativeApp.Services.CreateAsyncScope())
            {
                var runner = scope.ServiceProvider.GetRequiredService<MigrationRunner>();
                Assert.Equal(2, await runner.MigrateAsync(token));
                var context = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
                await context.Database.ExecuteSqlRawAsync("INSERT INTO widgets (name, quantity) VALUES ('kept', 42)", token);
            }

            await using var app = await Application.Configure([])
                .WithDatabase<ExampleDbContext>(
                    options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))),
                    ExampleDbContext.ConfigureModels)
                .WithAuthentication()
                .WithMigrations(CreateWidgets.Registration, AddWidgetDescription.Registration, LinkPackageNotes.Registration)
                .WithProvider<ExamplePackageServiceProvider>()
                .WithProvider<ExampleServiceProvider>()
                .WithRoutes<WebRoutes>()
                .WithRoutes<ApiRoutes>(prefix: "/api")
                .BuildAsync();
            await using var fullScope = app.NativeApp.Services.CreateAsyncScope();
            var fullRunner = fullScope.ServiceProvider.GetRequiredService<MigrationRunner>();
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM migrations";
            Assert.Equal(2L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            Assert.Equal(3, await fullRunner.MigrateAsync(token));
            Assert.Equal(0, await fullRunner.MigrateAsync(token));
            var fullContext = fullScope.ServiceProvider.GetRequiredService<ExampleDbContext>();
            var note = new PackageNote { Text = "package note" };
            fullContext.Add(note);
            await fullContext.SaveChangesAsync(token);
            var widget = new Widget { Name = "linked", Quantity = 3, PackageNoteId = note.Id };
            fullContext.Add(widget);
            await fullContext.SaveChangesAsync(token);
            Assert.True(note.Id > 0);
            Assert.True(widget.Id > 0);
            Assert.Equal(2, await fullContext.Set<Widget>().CountAsync(token));
            command.CommandText = "SELECT migration FROM migrations ORDER BY id";

            await using (var reader = await command.ExecuteReaderAsync(token))
            {
                var names = new List<string>();

                while (await reader.ReadAsync(token))
                {
                    names.Add(reader.GetString(0));
                }

                Assert.Equal(new[]
                {
                    CreateWidgets.Registration.Name,
                    CreatePackageNotes.Registration.Name,
                    AddWidgetDescription.Registration.Name,
                    LinkPackageNotes.Registration.Name,
                    CreateUsers.Registration.Name
                }, names);
            }

            for (var pass = 0; pass < 2; pass++)
            {
                Assert.Equal(42, await fullContext.Set<Widget>().AsNoTracking()
                    .Where(widget => widget.Name == "kept").Select(widget => widget.Quantity).SingleAsync(token));
                command.CommandText = """
                                      SELECT COUNT(*) FROM information_schema.table_constraints
                                      WHERE constraint_schema = DATABASE() AND
                                        ((table_name = 'widgets' AND constraint_type IN ('PRIMARY KEY', 'FOREIGN KEY')) OR
                                         (table_name = 'package_notes' AND constraint_type = 'PRIMARY KEY'))
                                      """;
                Assert.Equal(3L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
                command.CommandText = """
                                      SELECT COUNT(DISTINCT index_name) FROM information_schema.statistics WHERE table_schema = DATABASE()
                                      AND index_name IN ('IX_widgets_name', 'IX_widgets_package_note_id', 'IX_package_notes_text')
                                      """;
                Assert.Equal(3L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
                command.CommandText = "SELECT COUNT(*) FROM migrations WHERE batch = 2";
                Assert.Equal(3L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
                Assert.Equal(3, await fullRunner.RollbackAsync(token));
                Assert.Equal(42, await fullContext.Set<Widget>().AsNoTracking()
                    .Where(widget => widget.Name == "kept").Select(widget => widget.Quantity).SingleAsync(token));
                command.CommandText = "SELECT COUNT(*) FROM information_schema.table_constraints WHERE constraint_schema = DATABASE() AND constraint_type = 'FOREIGN KEY'";
                Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
                command.CommandText = """
                                      SELECT COUNT(*) FROM information_schema.table_constraints WHERE constraint_schema = DATABASE()
                                      AND table_name IN ('widgets', 'package_notes') AND constraint_type = 'PRIMARY KEY'
                                      """;
                Assert.Equal(2L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
                command.CommandText = """
                                      SELECT COUNT(DISTINCT index_name) FROM information_schema.statistics WHERE table_schema = DATABASE()
                                      AND index_name IN ('IX_widgets_name', 'IX_widgets_package_note_id', 'IX_package_notes_text')
                                      """;
                Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));

                if (pass == 0)
                {
                    Assert.Equal(3, await fullRunner.MigrateAsync(token));
                }
            }

            Assert.Equal(2, await fullRunner.RollbackAsync(token));
            Assert.Equal(0, await fullRunner.RollbackAsync(token));
        });

    [Fact]
    public Task PackageNotSelected_OnlyApplicationMigrationsRun()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var builder = Application.Configure([])
                .WithDatabase<ExampleDbContext>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithMigrations(CreateWidgets.Registration, AddWidgetDescription.Registration);
            await using var app = await builder.BuildAsync();
            await using var scope = app.NativeApp.Services.CreateAsyncScope();
            Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<MigrationRunner>().MigrateAsync(token));
            var context = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
            Assert.Equal(0, await context.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS Value FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'package_notes'").SingleAsync(token));
        });

    [Fact]
    public Task PackageSelectedWithoutApplicationMigrations_OnlyPackageMigrationsRun()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            await using var app = await Application.Configure([])
                .WithDatabase<ExampleDbContext>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithProvider<ExamplePackageServiceProvider>()
                .BuildAsync();
            await using var scope = app.NativeApp.Services.CreateAsyncScope();
            var runner = scope.ServiceProvider.GetRequiredService<MigrationRunner>();
            Assert.Equal(1, await runner.MigrateAsync(token));
            var context = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
            Assert.Equal(1, await context.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS Value FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'package_notes'").SingleAsync(token));
            Assert.Equal(1, await runner.RollbackAsync(token));
        });

    [Fact]
    public Task Migration_CanceledToken_PropagatesCancellation()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            await using var app = await Application.Configure([])
                .WithDatabase<ExampleDbContext>(options => options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))))
                .WithMigrations(CreateWidgets.Registration, AddWidgetDescription.Registration, LinkPackageNotes.Registration)
                .WithProvider<ExamplePackageServiceProvider>()
                .BuildAsync();
            await using var scope = app.NativeApp.Services.CreateAsyncScope();
            var runner = scope.ServiceProvider.GetRequiredService<MigrationRunner>();
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.MigrateAsync(cancellation.Token));
        });

}

public class ExampleSqliteMigrationIntegrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dispose_DesignTimeScopeFails_DisposesHostLastAndOnlyOnce(bool asynchronous)
    {
        var calls = new List<string>();
        var error = new InvalidOperationException("Scope disposal failed.");
        var scope = new TrackingAsyncDisposable(error, () => calls.Add("scope"));
        var host = new TrackingAsyncDisposable(onDispose: () => calls.Add("host"));
        var context = new ExampleDbContext(new DbContextOptionsBuilder<ExampleDbContext>().UseSqlite("Data Source=:memory:").Options, scope, host);

        var failure = asynchronous
            ? await Assert.ThrowsAsync<InvalidOperationException>(() => context.DisposeAsync().AsTask())
            : Assert.Throws<InvalidOperationException>(context.Dispose);
        Assert.Same(error, failure);
        await context.DisposeAsync();
        Assert.Equal(["scope", "host"], calls);
    }

    [Fact]
    public async Task MissingTargetTable_ThrowsAndDoesNotRecordMigration()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var token = TestContext.Current.CancellationToken;
        await connection.OpenAsync(token);
        var options = new DbContextOptionsBuilder<MissingTargetContext>().UseSqlite(connection).Options;
        await using var context = new MissingTargetContext(options);
        await context.Database.ExecuteSqlRawAsync("CREATE TABLE missing (id INTEGER PRIMARY KEY, parent_id INTEGER)", token);
        var exception = await Assert.ThrowsAsync<NotSupportedException>(() => context.Database.MigrateAsync(token));
        Assert.Contains("AddForeignKeyOperation", exception.Message);
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync(token));
    }

    [Fact]
    public async Task Migration_ProviderError_PropagatesWithoutHistory()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var token = TestContext.Current.CancellationToken;
        await connection.OpenAsync(token);
        await using var context = new ProviderErrorContext(new DbContextOptionsBuilder<ProviderErrorContext>().UseSqlite(connection).Options);
        await Assert.ThrowsAsync<SqliteException>(() => context.Database.MigrateAsync(token));
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync(token));
    }

    [Fact]
    public async Task Migration_ChangedModel_FailsPendingModelValidation()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var token = TestContext.Current.CancellationToken;
        await connection.OpenAsync(token);
        await using var context = new ChangedModelContext(new DbContextOptionsBuilder<ChangedModelContext>().UseSqlite(connection).Options);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => context.Database.MigrateAsync(token));
        Assert.Contains("PendingModelChangesWarning", exception.Message);
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync(token));
    }

    [Fact]
    public async Task Example_RuntimeAndDesignTime_UseSameSelectedModels()
    {
        await using var app = await Application.Configure([])
            .WithDatabase<ExampleDbContext>(
                models: ExampleDbContext.ConfigureModels,
                defaultConnectionString: "Data Source=example.db")
            .WithAuthentication()
            .WithApiTokens()
            .WithRBAC()
            .BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var runtime = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
        await using var designTime = new ExampleDbContextFactory().CreateDbContext([]);

        foreach (var context in new[] { runtime, designTime })
        {
            Assert.NotNull(context.Model.FindEntityType(typeof(Widget)));
            Assert.NotNull(context.Model.FindEntityType(typeof(User)));
            Assert.NotNull(context.Model.FindEntityType(typeof(PersonalAccessToken)));
            Assert.NotNull(context.Model.FindEntityType(typeof(LaraSharp.Auth.RBAC.Role)));
            Assert.NotNull(context.Model.FindEntityType(typeof(PackageNote)));
            var designModel = context.GetService<IDesignTimeModel>().Model;
            Assert.NotNull(designModel.FindEntityType(typeof(Widget)));
            Assert.NotNull(designModel.FindEntityType(typeof(User)));
            Assert.NotNull(designModel.FindEntityType(typeof(PersonalAccessToken)));
            Assert.NotNull(designModel.FindEntityType(typeof(PackageNote)));
        }

        Assert.Equal(runtime.Model.GetEntityTypes().Select(type => type.Name).Order(),
            designTime.Model.GetEntityTypes().Select(type => type.Name).Order());
    }

    [Fact]
    public void Migration_DefaultDown_ProducesNoOperations()
    {
        var migration = new IrreversibleMigration();
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.Sqlite");
        migration.Down(new Schema(builder));
        Assert.Empty(builder.Operations);
        Assert.Empty(migration.DownOperations);
    }

    private sealed class IrreversibleMigration : Migration
    {
        protected override void Up(Schema schema)
        {
        }
    }
}

public sealed class MissingTargetContext(DbContextOptions<MissingTargetContext> options) : DbContext(options);

[DbContext(typeof(MissingTargetContext))]
[Migration("20261217000000_MissingTarget")]
public sealed class MissingTargetMigration : Microsoft.EntityFrameworkCore.Migrations.Migration
{
    protected override void Up(MigrationBuilder builder)
        => builder.AddForeignKey("FK_missing", "missing", "parent_id", "parents", principalColumn: "id");
}

public sealed class ProviderErrorContext(DbContextOptions<ProviderErrorContext> options) : DbContext(options);

[DbContext(typeof(ProviderErrorContext))]
[Migration("20261217000000_ProviderError")]
public sealed class ProviderErrorMigration : Microsoft.EntityFrameworkCore.Migrations.Migration
{
    protected override void Up(MigrationBuilder builder)
        => builder.Sql("INSERT INTO nonexistent_table VALUES (1)");
}

public sealed class ChangedModelContext(DbContextOptions<ChangedModelContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
        => builder.Entity<ChangedModelRow>().HasKey(row => row.Id);
}

public sealed class ChangedModelRow
{
    public int Id { get; set; }
}

[DbContext(typeof(ChangedModelContext))]
public sealed class ChangedModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
    }
}

[DbContext(typeof(ChangedModelContext))]
[Migration("20261217000000_ChangedModel")]
public sealed class ChangedModelMigration : Microsoft.EntityFrameworkCore.Migrations.Migration
{
    protected override void Up(MigrationBuilder builder)
    {
    }
}

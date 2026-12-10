using Laravel.Database;
using Laravel.ExamplePackage;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class PublishedMigrationTests
{
    [Fact]
    public async Task Publish_BeforeRebuild_DoesNotChangeNativeHistory()
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
            await using var anchor = new SqliteConnection(connectionString);
            await anchor.OpenAsync(TestContext.Current.CancellationToken);
            var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                options =>
                {
                    options.UseProvider(new SqliteMigrationProvider(), connectionString);
                    options.AddMigration<OwnedCreateItems>();
                });
            await using var app = await builder.BuildAsync();
            await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);
            var command = Application.ConfigureCommands(
                ["migrate:publish", "--package", "laravel.examplepackage", "--project", project], configured =>
                {
                    configured.WithProvider<ExamplePackageServiceProvider>();
                    configured.WithDatabase<DatabaseRegistrationTests.TestContext>(
                        options => options.UseSqlite(connectionString),
                        options =>
                        {
                            options.UseProvider(new SqliteMigrationProvider(), connectionString);
                            options.AddMigration<OwnedCreateItems>();
                        });
                });

            Assert.Equal(0, await command.RunAsync());

            await using var sql = anchor.CreateCommand();
            sql.CommandText = "SELECT COUNT(*) FROM migrations";
            Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
            sql.CommandText = "SELECT COUNT(*) FROM migration_identities";
            Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
            sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'package_widgets'";
            Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PublishedMigration_WithOrWithoutPackage_RetainsIdentityAndRollsBack(bool registerPackage)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<PublishedItems>();
            });
        if (registerPackage)
            builder.NativeBuilder.Services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);
        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var sql = anchor.CreateCommand();
        sql.CommandText = "SELECT origin FROM migration_identities WHERE version = 20261211001";
        Assert.Equal("example-package", await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        sql.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261211001";
        Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await coordinator.RollbackAsync(1, TestContext.Current.CancellationToken);

        sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'published_items'";
        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        sql.CommandText = "SELECT COUNT(*) FROM migration_identities WHERE version = 20261211001";
        Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PublishedMigration_MismatchedPackage_FailsBeforeSchemaChange()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<MismatchedPublishedItems>();
            });
        builder.NativeBuilder.Services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        await using var sql = anchor.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('mismatch_items', 'migration_identities')";
        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("other-package", "published-items")]
    [InlineData("example-package", "other-id")]
    public async Task PublishedMigration_ConflictingReservation_PreservesReservationAndSchema(string origin, string id)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var sql = anchor.CreateCommand();
        sql.CommandText = "CREATE TABLE migration_identities (version INTEGER PRIMARY KEY, origin TEXT NOT NULL, migration_id TEXT NOT NULL); " +
                          "INSERT INTO migration_identities VALUES (20261211001, $origin, $id)";
        sql.Parameters.AddWithValue("$origin", origin);
        sql.Parameters.AddWithValue("$id", id);
        await sql.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<PublishedItems>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        sql.CommandText = "SELECT origin || '/' || migration_id FROM migration_identities WHERE version = 20261211001";
        Assert.Equal($"{origin}/{id}", await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'published_items'";
        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PublishedMigration_ExplicitIdentityAfterAssemblyRename_PreservesHistory()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var original = typeof(ExamplePackageServiceProvider).Assembly.GetType("Laravel.ExamplePackage.Database.CreatePackageWidgets", throwOnError: true)!;
        var first = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<PublishedPackageWidgets>();
            });
        first.NativeBuilder.Services.AddPackageMigrations(original);
        await using var app = await first.BuildAsync();
        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);
        var renamed = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<PublishedPackageWidgets>();
            });
        renamed.NativeBuilder.Services.AddPackageMigrations("laravel.examplepackage", typeof(RenamedPackageWidgets));
        await using var renamedApp = await renamed.BuildAsync();

        await renamedApp.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);
        var removed = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<PublishedPackageWidgets>();
            });
        await using var removedApp = await removed.BuildAsync();
        await removedApp.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var sql = anchor.CreateCommand();
        sql.CommandText = "SELECT origin FROM migration_identities WHERE version = 20261211002";
        Assert.Equal("laravel.examplepackage", await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        sql.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261211002";
        Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PublishedMigration_CrossAssemblyVersionCollision_RejectsBeforeReservation()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var original = typeof(ExamplePackageServiceProvider).Assembly.GetType("Laravel.ExamplePackage.Database.CreatePackageWidgets", throwOnError: true)!;
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<PublishedPackageWidgets>();
            });
        builder.NativeBuilder.Services.AddPackageMigrations("other-package", original);
        await using var app = await builder.BuildAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        Assert.Contains("20261211002", error.Message);
        await using var sql = anchor.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('package_widgets', 'migration_identities')";
        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PublishedMigration_DuplicateDeclarations_FailBeforeReservation()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<PublishedItems>();
                options.AddMigration<DuplicatePublishedItems>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        await using var sql = anchor.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('published_items', 'duplicate_published_items', 'migration_identities')";
        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PublishedMigration_AppliedWithoutReservationAfterPackageRemoval_FailsBeforeSchemaChange()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var sql = anchor.CreateCommand();
        sql.CommandText = "CREATE TABLE migrations (Version INTEGER NOT NULL PRIMARY KEY, AppliedOn TEXT, Description TEXT); " +
                          "INSERT INTO migrations (Version) VALUES (20261211001)";
        await sql.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<PublishedItems>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        sql.CommandText = "SELECT COUNT(*) FROM migration_identities";
        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'published_items'";
        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rollback_MissingPublishedDeclaration_PreservesHistoryUntilRestored(bool toVersion)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var completeBuilder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<PublishedItems>();
            });
        completeBuilder.NativeBuilder.Services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
        await using var complete = await completeBuilder.BuildAsync();
        var completeCoordinator = complete.NativeApp.Services.GetRequiredService<MigrationCoordinator>();
        await completeCoordinator.MigrateUpAsync(TestContext.Current.CancellationToken);
        var missingBuilder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options => options.UseProvider(new SqliteMigrationProvider(), connectionString));
        missingBuilder.NativeBuilder.Services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
        await using var missing = await missingBuilder.BuildAsync();
        var coordinator = missing.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => toVersion
            ? coordinator.RollbackToVersionAsync(0, TestContext.Current.CancellationToken)
            : coordinator.RollbackAsync(1, TestContext.Current.CancellationToken));

        await using var sql = anchor.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261211001";
        Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'published_items'";
        Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        if (toVersion)
            await completeCoordinator.RollbackToVersionAsync(0, TestContext.Current.CancellationToken);
        else
            await completeCoordinator.RollbackAsync(1, TestContext.Current.CancellationToken);

        Assert.Equal(0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

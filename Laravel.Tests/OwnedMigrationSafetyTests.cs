using Laravel.Database;
using Laravel.Tests.TestSupport;
using Laravel.ExampleApp.Database.Migrations;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Laravel.Tests;

public class OwnedMigrationSafetyTests
{
    [Fact]
    public async Task MigrateUp_DuplicateColumn_RollsBackAndDoesNotRecordVersion()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedDuplicateColumnMigration>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAnyAsync<Exception>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'duplicate_column'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261209031";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rollback_Failure_RespectsOwnedTransactionMetadata(bool transactional)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                if (transactional)
                    options.AddMigration<TransactionalOwnedRollback>();
                else
                    options.AddMigration<NontransactionalOwnedRollback>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();
        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAnyAsync<Exception>(() => coordinator.RollbackAsync(1, TestContext.Current.CancellationToken));

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_rollback_partial'";
        Assert.Equal(transactional ? 1L : 0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migrations WHERE Version = 20261208023";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_ScannedPackageMigration_RunsOnceUnderPackageOrigin()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.ScanAssemblyContaining<CreateItems>();
            });
        builder.NativeBuilder.Services.AddPackageMigrations("example", typeof(CreateItems));
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'items'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT origin FROM migration_identities WHERE version = 20261208001";
        Assert.Equal("example", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MigrateUp_Failure_RespectsOwnedTransactionMetadata(bool transactional)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE owned_conflict (id INTEGER)";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                if (transactional)
                    options.AddMigration<TransactionalOwnedMigration>();
                else
                    options.AddMigration<NontransactionalOwnedMigration>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAnyAsync<Exception>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_partial'";
        Assert.Equal(transactional ? 0L : 1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_DescriptionMetadata_IsRecordedInHistory()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<DescribedOwnedMigration>();
            });
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT Description FROM migrations WHERE Version = 20261208021";
        Assert.Equal("Owned metadata description", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_BreakingMetadata_RequiresNativeOptIn()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<BreakingOwnedMigration>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_breaking'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_ProviderParameterSyntax_UsesProviderMarkersForReservations()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]);
        Configure(builder, connectionString, false);
        builder.NativeBuilder.Services.Replace(ServiceDescriptor.Singleton<IMigrationParameterSyntax, ColonMigrationParameterSyntax>());
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT migration_id FROM migration_identities WHERE version = 20261208001";
        Assert.Equal("create-owned-items", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_ActivationFailure_PropagatesOriginalWithoutSchemaChanges()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var error = new InvalidOperationException("activation failed");
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedActivationFailure>();
            });
        builder.NativeBuilder.Services.AddSingleton(error);
        await using var app = await builder.BuildAsync();

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        Assert.Same(error, actual);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'activation_failure'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_ConcurrentDifferentReservation_PropagatesUniqueConflict()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE migration_identities (version INTEGER PRIMARY KEY ON CONFLICT FAIL, origin TEXT NOT NULL, migration_id TEXT NOT NULL); " +
            "CREATE TRIGGER reservation_race BEFORE INSERT ON migration_identities BEGIN " +
            "INSERT INTO migration_identities VALUES (NEW.version, NEW.origin, 'other'); END";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        await using var app = await Build(connectionString, false);

        await Assert.ThrowsAsync<SqliteException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_items'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MigrationBoundary_SqlFailure_LogsMigrationContextWithoutException(bool startup)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE owned_items (id INTEGER)";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        using var logs = new MigrationLogCapture();
        var app = Application.ConfigureCommands(startup ? [] : ["migrate"], builder =>
        {
            builder.NativeBuilder.Logging.ClearProviders();
            builder.NativeBuilder.Logging.AddProvider(logs);
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                options =>
                {
                    options.UseProvider(new SqliteMigrationProvider(), connectionString);
                    options.AddMigration<OwnedCreateItems>();
                },
                migrateOnStartup: startup);
        });

        if (startup)
            await Assert.ThrowsAnyAsync<Exception>(() => app.RunAsync());
        else
        {
            Assert.NotEqual(0, await app.RunAsync());
            Assert.NotNull(app.Error);
        }

        var entry = Assert.Single(logs.Entries);
        Assert.Equal(20261208001L, entry.Properties["Version"]);
        Assert.Equal("application", entry.Properties["Origin"]);
        Assert.Equal("create-owned-items", entry.Properties["MigrationId"]);
        Assert.Null(entry.Exception);
        Assert.DoesNotContain(connectionString, string.Join(" ", entry.Properties.Values));
        Assert.DoesNotContain("CREATE TABLE", string.Join(" ", entry.Properties.Values));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Providers_RegisterImmediatelyAndBootInSelectionOrderBeforeMigration(bool packageFirst)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var events = new MigrationProviderEvents();
        var builder = Application.Configure([]);
        builder.NativeBuilder.Services.AddSingleton(events);
        builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connectionString
        });

        if (packageFirst)
            builder.WithProvider<PackageMigrationServiceProvider>().WithProvider<ApplicationMigrationServiceProvider>();
        else
            builder.WithProvider<ApplicationMigrationServiceProvider>().WithProvider<PackageMigrationServiceProvider>();
        Assert.Equal(packageFirst ? ["package register", "application register"] : ["application register", "package register"], events.Calls);

        await using var app = await builder.BuildAsync();
        Assert.Equal(packageFirst
            ? ["package register", "application register", "package boot", "application boot"]
            : ["application register", "package register", "application boot", "package boot"], events.Calls);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_items'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migration_identities WHERE version = 20261208002 AND origin = 'example'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_InterruptedReservations_RetainsPartialReservationsAndRetries()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE migration_identities (version INTEGER PRIMARY KEY, origin TEXT NOT NULL, migration_id TEXT NOT NULL); " +
            "CREATE TRIGGER fail_second BEFORE INSERT ON migration_identities WHEN NEW.version = 20261208002 " +
            "BEGIN SELECT RAISE(FAIL, 'reservation interrupted'); END";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        await using var app = await Build(connectionString, true);
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await Assert.ThrowsAsync<SqliteException>(() => coordinator.MigrateUpAsync(TestContext.Current.CancellationToken));

        command.CommandText = "SELECT COUNT(*) FROM migration_identities";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('owned_items', 'owned_second')";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "DROP TRIGGER fail_second";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        command.CommandText = "SELECT COUNT(*) FROM migration_identities";
        Assert.Equal(2L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(2L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_SeparateHosts_IsolateCatalogHistoryAndMigrationLifetime()
    {
        var firstConnection = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var secondConnection = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var firstAnchor = new SqliteConnection(firstConnection);
        await using var secondAnchor = new SqliteConnection(secondConnection);
        await firstAnchor.OpenAsync(TestContext.Current.CancellationToken);
        await secondAnchor.OpenAsync(TestContext.Current.CancellationToken);
        var lifetime = new OwnedMigrationLifetime();
        var firstBuilder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(firstConnection),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), firstConnection);
                options.AddMigration<OwnedLifetimeMigration>();
            });
        firstBuilder.NativeBuilder.Services.AddSingleton(lifetime);
        await using var first = await firstBuilder.BuildAsync();
        await using var second = await Build(secondConnection, false);

        await first.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);
        await second.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, lifetime.Activations);
        Assert.Equal(1, lifetime.Disposals);
        await using var sql = firstAnchor.CreateCommand();
        sql.CommandText = "SELECT Version FROM migrations";
        Assert.Equal(20261208005L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        await using var secondSql = secondAnchor.CreateCommand();
        secondSql.CommandText = "SELECT Version FROM migrations";
        Assert.Equal(20261208001L, await secondSql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        secondSql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_lifetime'";
        Assert.Equal(0L, await secondSql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MigrationBoundary_IdentityConflict_LogsValidatedContextOnce(bool startup)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE migration_identities (version INTEGER PRIMARY KEY, origin TEXT NOT NULL, migration_id TEXT NOT NULL); " +
            "INSERT INTO migration_identities VALUES (20261208001, 'application', 'other')";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        using var logs = new MigrationLogCapture();
        var app = Application.ConfigureCommands(startup ? [] : ["migrate"], builder =>
        {
            builder.NativeBuilder.Logging.ClearProviders();
            builder.NativeBuilder.Logging.AddProvider(logs);
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite(connectionString),
                options =>
                {
                    options.UseProvider(new SqliteMigrationProvider(), connectionString);
                    options.AddMigration<OwnedCreateItems>();
                },
                migrateOnStartup: startup);
        });

        if (startup)
            await Assert.ThrowsAsync<InvalidOperationException>(() => app.RunAsync());
        else
        {
            Assert.NotEqual(0, await app.RunAsync());
            Assert.IsType<InvalidOperationException>(app.Error);
        }

        var entry = Assert.Single(logs.Entries);
        Assert.Equal(20261208001L, entry.Properties["Version"]);
        Assert.Equal("application", entry.Properties["Origin"]);
        Assert.Equal("create-owned-items", entry.Properties["MigrationId"]);
        Assert.Null(entry.Exception);
        Assert.DoesNotContain(connectionString, string.Join(" ", entry.Properties.Values));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MigrateUp_ReservationInsertFailure_AcceptsOnlyMatchingUniqueConflict(bool uniqueConflict)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE migration_identities (version INTEGER PRIMARY KEY ON CONFLICT FAIL, origin TEXT NOT NULL, migration_id TEXT NOT NULL); " +
            "CREATE TRIGGER reservation_race BEFORE INSERT ON migration_identities BEGIN " +
            "INSERT INTO migration_identities VALUES (NEW.version, NEW.origin, NEW.migration_id); " +
            (uniqueConflict ? "" : "SELECT RAISE(FAIL, 'not a uniqueness error'); ") + "END";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        var detector = new RecordingUniqueViolationDetector();
        var builder = Application.Configure([]);
        Configure(builder, connectionString, false);
        builder.NativeBuilder.Services.Replace(ServiceDescriptor.Singleton<IMigrationUniqueViolationDetector>(detector));
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        if (uniqueConflict)
            await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);
        else
            await Assert.ThrowsAsync<SqliteException>(() => coordinator.MigrateUpAsync(TestContext.Current.CancellationToken));

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_items'";
        Assert.Equal(uniqueConflict ? 1L : 0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, detector.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MigrateUp_PackageRegistration_ExecutesAndReservesPackageMigrations(bool registerFirst)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]);
        if (registerFirst)
            builder.NativeBuilder.Services.AddPackageMigrations("example", typeof(OwnedSecondMigration));
        Configure(builder, connectionString, false);
        if (!registerFirst)
            builder.NativeBuilder.Services.AddPackageMigrations("example", typeof(OwnedSecondMigration));
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'owned_second'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT origin FROM migration_identities WHERE version = 20261208002";
        Assert.Equal("example", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task MigrateUp_InvalidCatalog_RejectsBeforeSchemaChanges(int scenario)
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
                switch (scenario)
                {
                    case 0:
                        options.AddMigration<MissingOwnedVersion>();
                        break;
                    case 1:
                        options.AddMigration<DuplicateOwnedVersion>();
                        break;
                    case 2:
                        options.AddMigration<InvalidOwnedId>();
                        break;
                    default:
                        options.AddMigration<DuplicateOwnedIdentity>();
                        break;
                }
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('owned_items', 'invalid_owned', 'migration_identities')";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rollback_MissingOwnedMigration_PreservesHistoryAndRetries(bool toVersion)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var complete = await Build(connectionString, true);
        await complete.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);
        await using var missing = await Build(connectionString, false);
        var coordinator = missing.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => toVersion
            ? coordinator.RollbackToVersionAsync(0, TestContext.Current.CancellationToken)
            : coordinator.RollbackAsync(1, TestContext.Current.CancellationToken));

        Assert.Contains("20261208002", error.Message);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(2L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('owned_items', 'owned_second')";
        Assert.Equal(2L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await complete.NativeApp.Services.GetRequiredService<MigrationCoordinator>().RollbackToVersionAsync(0, TestContext.Current.CancellationToken);
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_AppliedVersionWithoutReservation_RejectsBeforeSchemaChange()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = anchor.CreateCommand();
        command.CommandText = "CREATE TABLE migrations (Version INTEGER NOT NULL PRIMARY KEY, AppliedOn TEXT, Description TEXT); " +
            "INSERT INTO migrations (Version) VALUES (20261208001)";
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        await using var app = await Build(connectionString, true);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        Assert.Contains("20261208001", error.Message);
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('owned_items', 'owned_second')";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migration_identities";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RollbackCommand_MissingOwnedMigration_PreservesHistoryAndRetries()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        await using var complete = await Build(connectionString, true);
        await complete.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);
        var command = Application.ConfigureCommands(["migrate:rollback"], builder => Configure(builder, connectionString, false));

        Assert.NotEqual(0, await command.RunAsync());
        Assert.Contains("20261208002", Assert.IsType<InvalidOperationException>(command.Error).Message);
        await using var sql = anchor.CreateCommand();
        sql.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(2L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        sql.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('owned_items', 'owned_second')";
        Assert.Equal(2L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        var retry = Application.ConfigureCommands(["migrate:rollback"], builder => Configure(builder, connectionString, true));
        Assert.Equal(0, await retry.RunAsync());
        Assert.Equal(1L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    private static Task<Application> Build(string connectionString, bool includeSecond)
    {
        var builder = Application.Configure([]);
        Configure(builder, connectionString, includeSecond);
        return builder.BuildAsync();
    }

    private static void Configure(Laravel.Foundation.ApplicationBuilder builder, string connectionString, bool includeSecond)
    {
        builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateItems>();
                if (includeSecond)
                    options.AddMigration<OwnedSecondMigration>();
            });
    }
}

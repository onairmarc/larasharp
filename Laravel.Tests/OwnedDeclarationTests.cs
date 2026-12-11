using Laravel.Database;
using Laravel.Tests.TestSupport;
using FluentMigrator.Runner;
using FluentMigrator.Runner.Conventions;
using FluentMigrator.Runner.Initialization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class OwnedDeclarationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MigrateUp_FilteredInvalidDeclaration_FailsBeforeReservations(bool missingVersion)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                if (missingVersion)
                    options.AddMigration<MissingOwnedVersion>();
                else
                {
                    options.AddMigration<OwnedCreateItems>();
                    options.AddMigration<DuplicateOwnedVersion>();
                }
            });
        builder.NativeBuilder.Services.Configure<TypeFilterOptions>(options => options.Namespace = "Not.Selected");
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'migration_identities'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("Laravel.Tests.TestSupport", false, true)]
    [InlineData("Laravel.Tests", true, true)]
    [InlineData("Laravel.Tests", false, false)]
    [InlineData("Laravel.Tests.TestSupportOther", true, false)]
    public async Task MigrationDiscovery_NamespaceFilter_MatchesNativeSelection(string filter, bool nested, bool included)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<AutomaticReversalMigration>();
                options.AddMigration<BeforeProfilesOwnedMaintenance>();
            });
        builder.NativeBuilder.Services.Configure<TypeFilterOptions>(options =>
        {
            options.Namespace = filter;
            options.NestedNamespaces = nested;
        });
        await using var app = await builder.BuildAsync();
        using var scope = app.NativeApp.Services.CreateScope();

        var migrations = scope.ServiceProvider.GetRequiredService<IMigrationInformationLoader>().LoadMigrations();
        var maintenance = scope.ServiceProvider.GetRequiredService<IMaintenanceLoader>()
            .LoadMaintenance(FluentMigrator.MigrationStage.BeforeProfiles);

        Assert.Equal(included, migrations.ContainsKey(20261210001));
        Assert.Equal(included, maintenance.Count != 0);
    }

    [Fact]
    public async Task MigrateUp_OriginalTypeConstraintThrows_PropagatesWithoutVersionHistory()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<ConstraintFailureMigration>();
            });
        await using var app = await builder.BuildAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        Assert.Equal("constraint failed", error.Message);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_OriginalTypeConstraint_UsesNativeVersionSnapshot()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<AutomaticReversalMigration>();
                options.AddMigration<ConstrainedOwnedMigration>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'constrained_owned'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_MaintenanceOrderingAndProfileSelection_MatchNativeRunner()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.SelectProfile("demo");
                options.AddMigration<BeforeAllOwnedMaintenance>();
                options.AddMigration<ZebraOrderedMaintenance>();
                options.AddMigration<AlphaOrderedMaintenance>();
                options.AddMigration<OtherOwnedProfile>();
                options.AddMigration<DemoOwnedProfile>();
                options.AddMigration<AutomaticReversalMigration>();
            });
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT group_concat(name, ',') FROM declaration_events";
        Assert.Equal("alpha,zebra,profile", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(2026, 12, 10, 8, 9, 7)]
    [InlineData(2000, 2, 29, 0, 0, 0)]
    [InlineData(9999, 12, 31, 23, 59, 59)]
    public void TimestampedMigration_Version_MatchesPinnedNativeAttribute(
        ushort year, ushort month, ushort day, ushort hour, ushort minute, ushort second)
    {
        var owned = new TimestampedMigrationAttribute(year, month, day, hour, minute, second);
        var native = new FluentMigrator.TimestampedMigrationAttribute(year, month, day, hour, minute, second);

        Assert.Equal(native.Version, owned.Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("blue")]
    [InlineData("red")]
    [InlineData("blue,green")]
    [InlineData("blue,red")]
    public async Task MigrationTagFilter_SelectedTags_MatchesPinnedNativeConventions(string selected)
    {
        var tags = selected.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.SelectTags(true, tags);
                options.AddMigration<TaggedOwnedMigration>();
                options.AddMigration<AllTaggedOwnedMigration>();
            });
        await using var app = await builder.BuildAsync();
        using var scope = app.NativeApp.Services.CreateScope();
        var migrations = scope.ServiceProvider.GetRequiredService<IMigrationInformationLoader>().LoadMigrations();
        var native = new MigrationRunnerConventions();

        Assert.Equal(native.HasRequestedTags(typeof(TaggedOwnedMigration), tags, true), migrations.ContainsKey(20261210004));
        Assert.Equal(native.HasRequestedTags(typeof(AllTaggedOwnedMigration), tags, true), migrations.ContainsKey(20261210007));
    }

    [Fact]
    public async Task MigrateUp_ActivationAndConventionCleanupFailures_PreservesBothExceptions()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var activation = new InvalidOperationException("declaration activation");
        var cleanup = new InvalidOperationException("convention disposal");
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.SelectProfile("activation-failure");
                options.AddMigration<AutomaticReversalMigration>();
                options.AddMigration<ActivationFailureProfile>();
            });
        builder.NativeBuilder.Services.AddSingleton(activation);
        builder.NativeBuilder.Services.AddScoped<IConventionSet>(_ => new FailingConventionSet(cleanup));
        await using var app = await builder.BuildAsync();

        var error = await Assert.ThrowsAsync<AggregateException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        Assert.Contains(activation, error.InnerExceptions);
        Assert.Contains(cleanup, error.InnerExceptions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MigrateUp_DeclarationActivationFailure_PropagatesOriginalException(bool profile)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var failure = new InvalidOperationException("declaration activation");
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<AutomaticReversalMigration>();
                if (profile)
                {
                    options.SelectProfile("activation-failure");
                    options.AddMigration<ActivationFailureProfile>();
                }
                else
                    options.AddMigration<ActivationFailureMaintenance>();
            });
        builder.NativeBuilder.Services.AddSingleton(failure);
        await using var app = await builder.BuildAsync();

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        Assert.Same(failure, actual);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_ConventionCleanupFailure_PropagatesOriginalException()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var failure = new InvalidOperationException("convention disposal");
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<AutomaticReversalMigration>();
            });
        builder.NativeBuilder.Services.AddScoped<IConventionSet>(_ => new FailingConventionSet(failure));
        await using var app = await builder.BuildAsync();

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        Assert.Same(failure, actual);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_AutomaticScript_UsesConfiguredAutoNameConventionAndOriginalType()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var convention = new RecordingAutoNameConvention();
        var conventions = new DefaultConventionSet();
        conventions.AutoNameConventions.Clear();
        conventions.AutoNameConventions.Add(convention);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<AutomaticOwnedScript>();
            });
        builder.NativeBuilder.Services.AddScoped<IConventionSet>(_ => conventions);
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        Assert.Equal(typeof(AutomaticOwnedScript), convention.MigrationType);
        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'automatic_owned_script'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_MaintenanceAndProfile_UseAndDisposeRunnerScope()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var events = new DeclarationScopeEvents();
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.SelectProfile("scoped");
                options.AddMigration<AutomaticReversalMigration>();
                options.AddMigration<ScopedOwnedMaintenance>();
                options.AddMigration<ScopedOwnedProfile>();
            });
        builder.NativeBuilder.Services.AddSingleton(events);
        builder.NativeBuilder.Services.AddScoped<DeclarationScope>();
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, events.Events.Count);
        var id = events.Events[0]["maintenance:".Length..];
        Assert.Equal($"maintenance:{id}", events.Events[0]);
        Assert.Equal($"profile:{id}", events.Events[1]);
        Assert.Equal($"disposed:{id}", events.Events[2]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MigrateUp_MaintenanceFailure_RespectsTransactionBehavior(bool transactional)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<AutomaticReversalMigration>();
                if (transactional)
                    options.AddMigration<TransactionalFailingMaintenance>();
                else
                    options.AddMigration<NontransactionalFailingMaintenance>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAnyAsync<Exception>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'maintenance_partial'";
        Assert.Equal(transactional ? 0L : 1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("blue", true)]
    [InlineData("red", false)]
    public async Task MigrateUp_TaggedMaintenance_RespectsSelectedTags(string tag, bool matches)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.SelectTags(true, tag);
                options.AddMigration<AutomaticReversalMigration>();
                options.AddMigration<TaggedOwnedMaintenance>();
            });
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'tagged_maintenance'";
        Assert.Equal(matches ? 1L : 0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MigrateUp_ProfileFailure_PropagatesAndRetainsCompletedVersion()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.SelectProfile("failure");
                options.AddMigration<FailingOwnedProfile>();
                options.AddMigration<AutomaticReversalMigration>();
            });
        await using var app = await builder.BuildAsync();

        await Assert.ThrowsAnyAsync<Exception>(() =>
            app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken));

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MigrateUp_AutomaticScript_UsesOriginalAssemblyAndPreservesFailureHistory(bool missing)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                if (missing)
                    options.AddMigration<MissingOwnedScript>();
                else
                    options.AddMigration<AutomaticOwnedScript>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        if (missing)
            await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.MigrateUpAsync(TestContext.Current.CancellationToken));
        else
            await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(missing ? 0L : 1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        if (!missing)
        {
            await coordinator.RollbackAsync(1, TestContext.Current.CancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'automatic_owned_script'";
            Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task MigrateUp_MaintenanceAndSelectedProfile_RunAtNativeStages()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.SelectProfile("demo");
                options.AddMigration<BeforeAllOwnedMaintenance>();
                options.AddMigration<BeforeProfilesOwnedMaintenance>();
                options.AddMigration<DemoOwnedProfile>();
                options.AddMigration<AutomaticReversalMigration>();
            });
        await using var app = await builder.BuildAsync();

        using var scope = app.NativeApp.Services.CreateScope();
        var maintenance = scope.ServiceProvider.GetRequiredService<IMaintenanceLoader>()
            .LoadMaintenance(FluentMigrator.MigrationStage.BeforeAll);
        Assert.Equal(nameof(BeforeAllOwnedMaintenance), Assert.Single(maintenance).GetName());

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT group_concat(name, ',') FROM declaration_events";
        Assert.Equal("maintenance,profile", await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("blue", true)]
    [InlineData("red", false)]
    public async Task MigrateUp_SelectedTags_ApplyMatchingDeclarations(string tag, bool matches)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.SelectTags(true, tag);
                options.AddMigration<TaggedOwnedMigration>();
                options.AddMigration<AutomaticReversalMigration>();
            });
        await using var app = await builder.BuildAsync();

        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'tagged_owned'";
        Assert.Equal(matches ? 1L : 0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'automatic_reversal'";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TimestampedMigration_Discovery_PreservesVersionAndTraits()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<TimestampedOwnedMigration>();
            });
        await using var app = await builder.BuildAsync();
        using var scope = app.NativeApp.Services.CreateScope();
        var information = scope.ServiceProvider.GetRequiredService<IMigrationInformationLoader>().LoadMigrations()[20261210080907L];

        Assert.True(information.HasTrait("category"));
        Assert.Equal("example", information.Trait("category"));
        Assert.False(information.HasTrait("missing"));
        Assert.Equal("20261210080907: TimestampedOwnedMigration", information.GetName());
        await app.NativeApp.Services.GetRequiredService<MigrationCoordinator>().MigrateUpAsync(TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT Version FROM migrations";
        Assert.Equal(20261210080907L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT Description FROM migrations";
        Assert.Equal(nameof(TimestampedOwnedMigration), await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TimestampedMigrationAttribute_ValidDate_UsesNativeVersionFormat()
    {
        var minute = new TimestampedMigrationAttribute(2026, 12, 10, 8, 9);
        var second = new TimestampedMigrationAttribute(2026, 12, 10, 8, 9, 7);

        Assert.Equal(20261210080900L, minute.Version);
        Assert.Equal(20261210080907L, second.Version);
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimestampedMigrationAttribute(2026, 13, 10, 8, 9));
    }

    [Fact]
    public async Task Rollback_AutoReversingMigration_ReversesNativeExpressions()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<AutomaticReversalMigration>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);
        await coordinator.RollbackAsync(1, TestContext.Current.CancellationToken);

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'automatic_reversal'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'migrations'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rollback_IrreversibleMigration_PreservesSchemaAndHistory(bool autoReversing)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var anchor = new SqliteConnection(connectionString);
        await anchor.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                if (autoReversing)
                    options.AddMigration<IrreversibleReversalMigration>();
                else
                    options.AddMigration<ForwardOnlyOwnedMigration>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();
        await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAnyAsync<Exception>(() => coordinator.RollbackAsync(1, TestContext.Current.CancellationToken));

        await using var command = anchor.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = " +
            (autoReversing ? "'irreversible_reversal'" : "'forward_only_owned'");
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        command.CommandText = "SELECT COUNT(*) FROM migrations";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}

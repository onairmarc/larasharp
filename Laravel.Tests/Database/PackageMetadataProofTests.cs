using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Laravel.ExamplePackage;
using Laravel.ExampleApp;
using Laravel.ExampleApp.Database;
using Laravel.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests.Database;

public class PackageMetadataProofTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
{
    [Fact]
    public async Task Factory_HostOptions_MatchRuntimeAndIsolateHistory()
    {
        await using var app = await PortableProofContextFactory.ConfigureProof([]).BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var runtime = scope.ServiceProvider.GetRequiredService<PortableProofContext>();
        var host = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
        await using var designTime = new PortableProofContextFactory().CreateDbContext([]);

        Assert.Equal(host.Database.ProviderName, runtime.Database.ProviderName);
        Assert.Equal(runtime.Database.ProviderName, designTime.Database.ProviderName);
        Assert.Equal(host.Database.GetConnectionString(), runtime.Database.GetConnectionString());
        Assert.Equal(runtime.Database.GetConnectionString(), designTime.Database.GetConnectionString());
        var runtimeOptions = RelationalOptionsExtension.Extract(runtime.GetService<IDbContextOptions>());
        var designOptions = RelationalOptionsExtension.Extract(designTime.GetService<IDbContextOptions>());
        Assert.Equal("__EFMigrationsHistory_PortableProof", runtimeOptions.MigrationsHistoryTableName);
        Assert.Equal(runtimeOptions.MigrationsHistoryTableName, designOptions.MigrationsHistoryTableName);
        Assert.Equal(runtime.GetService<IMigrationsAssembly>().Assembly, designTime.GetService<IMigrationsAssembly>().Assembly);
        Assert.False(runtime.Database.HasPendingModelChanges());
        Assert.False(designTime.Database.HasPendingModelChanges());
        await runtime.DisposeAsync();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ExampleDbContext>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Context_DisposalFailures_PreservesBothAndDisposesOnce(bool asynchronous)
    {
        var first = new InvalidOperationException("scope failure");
        var second = new InvalidOperationException("host failure");
        var scope = new TrackingAsyncDisposable(first);
        var host = new TrackingAsyncDisposable(second);
        var options = new DbContextOptionsBuilder<PortableProofContext>().UseSqlite("Data Source=:memory:").Options;
        var context = new PortableProofContext(options);
        context.AttachDesignTimeResources(scope, host);

        var error = asynchronous
            ? await Assert.ThrowsAsync<AggregateException>(async () => await context.DisposeAsync())
            : Assert.Throws<AggregateException>(() => context.Dispose());
        Assert.Equal(new[] { first, second }, error.InnerExceptions);
        await context.DisposeAsync();
        Assert.Equal(1, scope.DisposalCount);
        Assert.Equal(1, host.DisposalCount);
    }

    [Fact]
    public async Task Context_Attachment_RejectsInvalidOrRepeatedOwnership()
    {
        var options = new DbContextOptionsBuilder<PortableProofContext>().UseSqlite("Data Source=:memory:").Options;
        var context = new PortableProofContext(options);
        var scope = new TrackingAsyncDisposable();
        var host = new TrackingAsyncDisposable();
        Assert.Throws<ArgumentNullException>(() => context.AttachDesignTimeResources(null!, host));
        context.AttachDesignTimeResources(scope, host);
        var rejected = new TrackingAsyncDisposable();
        Assert.Throws<InvalidOperationException>(() => context.AttachDesignTimeResources(rejected, host));
        await context.DisposeAsync();
        Assert.Throws<InvalidOperationException>(() => context.AttachDesignTimeResources(rejected, host));
        Assert.Equal(1, scope.DisposalCount);
        Assert.Equal(1, host.DisposalCount);
        Assert.Equal(0, rejected.DisposalCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Snapshot_UnchangedModel_HasNoPendingChanges(bool mysql)
    {
        var options = new DbContextOptionsBuilder<PackageMetadataProofContext>();

        if (mysql)
        {
            options.UseMySql("Server=localhost;Database=unused;User ID=root;Password=unused",
                new MySqlServerVersion(new Version(8, 0, 0)));
        }
        else
        {
            options.UseSqlite("Data Source=:memory:");
        }

        using var context = new PackageMetadataProofContext(options.Options);
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Snapshot_ChangedModel_RejectsMigration(bool mysql)
    {
        var options = new DbContextOptionsBuilder<PortableDriftContext>();

        if (mysql)
        {
            options.UseMySql("Server=localhost;Database=unused;User ID=root;Password=unused",
                new MySqlServerVersion(new Version(8, 0, 0)));
        }
        else
        {
            options.UseSqlite("Data Source=:memory:");
        }

        options.ConfigureWarnings(warnings => warnings.Throw(RelationalEventId.PendingModelChangesWarning));
        await using var context = new PortableDriftContext(options.Options);
        Assert.True(context.Database.HasPendingModelChanges());
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => context.Database.MigrateAsync(TestContext.Current.CancellationToken));
        Assert.Contains("PendingModelChangesWarning", error.Message);
    }

    [Fact]
    public async Task PortableMetadata_Sqlite_UpgradesAndRebuildsBothDirections()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(token);
        var options = new DbContextOptionsBuilder<PortableProofContext>().UseSqlite(connection)
            .ConfigureWarnings(warnings => warnings.Throw(RelationalEventId.PendingModelChangesWarning)).Options;
        await using var context = new PortableProofContext(options);
        Assert.False(context.Database.HasPendingModelChanges());
        var assembly = context.GetService<IMigrationsAssembly>();
        Assert.Equal(typeof(PortableProofContext).Assembly, assembly.Assembly);
        Assert.IsType<PortableProofSnapshot>(assembly.ModelSnapshot);
        Assert.Equal(2, assembly.Migrations.Count);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("20261217000000_ProofInitial", token);
        await context.Database.ExecuteSqlRawAsync("INSERT INTO proof_rows (Id) VALUES (1)", token);
        await context.Database.MigrateAsync(token);
        await context.Database.MigrateAsync(token);
        Assert.Equal(2, (await context.Database.GetAppliedMigrationsAsync(token)).Count());
        var generated = new PortableGeneratedRow();
        context.Add(generated);
        await context.SaveChangesAsync(token);
        Assert.True(generated.Id > 0);
        await context.Set<PortableProofRow>().Where(row => row.Id == 1)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.Note, "kept"), token);
        Assert.Equal("kept", (await context.Set<PortableProofRow>().SingleAsync(token)).Note);
        await Assert.ThrowsAsync<SqliteException>(() => context.Database.ExecuteSqlRawAsync("INSERT INTO proof_rows (Id) VALUES (0)", token));
        await migrator.MigrateAsync("20261217000000_ProofInitial", token);
        Assert.Equal(1L, await context.Set<PortableProofRow>().Select(row => row.Id).SingleAsync(token));
        await context.Database.ExecuteSqlRawAsync("INSERT INTO proof_rows (Id) VALUES (0)", token);
        await context.Database.ExecuteSqlRawAsync("DELETE FROM proof_rows WHERE Id = 0", token);
        await context.Database.MigrateAsync(token);
        Assert.Equal(1L, await context.Set<PortableProofRow>().Select(row => row.Id).SingleAsync(token));
    }

    [Fact]
    public Task PortableMetadata_MySql_UpgradesAndRollsBack()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<PortableProofContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0)))
                .ConfigureWarnings(warnings => warnings.Throw(RelationalEventId.PendingModelChangesWarning)).Options;
            await using var context = new PortableProofContext(options);
            Assert.False(context.Database.HasPendingModelChanges());
            var assembly = context.GetService<IMigrationsAssembly>();
            Assert.Equal(typeof(PortableProofContext).Assembly, assembly.Assembly);
            Assert.IsType<PortableProofSnapshot>(assembly.ModelSnapshot);
            Assert.Equal(2, assembly.Migrations.Count);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync("20261217000000_ProofInitial", token);
            await context.Database.ExecuteSqlRawAsync("INSERT INTO proof_rows (Id) VALUES (1)", token);
            await context.Database.MigrateAsync(token);
            await context.Database.MigrateAsync(token);
            Assert.Equal(2, (await context.Database.GetAppliedMigrationsAsync(token)).Count());
            var generated = new PortableGeneratedRow();
            context.Add(generated);
            await context.SaveChangesAsync(token);
            Assert.True(generated.Id > 0);
            await context.Set<PortableProofRow>().Where(row => row.Id == 1)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.Note, "kept"), token);
            Assert.Equal("kept", (await context.Set<PortableProofRow>().SingleAsync(token)).Note);
            await Assert.ThrowsAsync<MySqlException>(() => context.Database.ExecuteSqlRawAsync("INSERT INTO proof_rows (Id) VALUES (0)", token));
            await migrator.MigrateAsync("20261217000000_ProofInitial", token);
            Assert.Equal(1L, await context.Set<PortableProofRow>().Select(row => row.Id).SingleAsync(token));
            await context.Database.ExecuteSqlRawAsync("INSERT INTO proof_rows (Id) VALUES (0)", token);
            await context.Database.ExecuteSqlRawAsync("DELETE FROM proof_rows WHERE Id = 0", token);
            await context.Database.MigrateAsync(token);
            Assert.Equal(1L, await context.Set<PortableProofRow>().Select(row => row.Id).SingleAsync(token));
        });
}

public sealed class PackageMetadataProofContext(DbContextOptions<PackageMetadataProofContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PackageMetadataProofRow>(entity =>
        {
            entity.ToTable("proof_rows");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
        });
    }
}

public sealed class PackageMetadataProofRow
{
    public long Id { get; set; }
}

[DbContext(typeof(PackageMetadataProofContext))]
public sealed class PackageMetadataProofSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity("Laravel.Tests.Database.PackageMetadataProofRow", entity =>
        {
            entity.Property<long>("Id").ValueGeneratedNever();
            entity.HasKey("Id");
            entity.ToTable("proof_rows");
        });
    }
}

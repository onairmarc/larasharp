using LaraSharp.ExamplePackage;
using LaraSharp.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace LaraSharp.Tests.Database;

public class SharedMigrationProofTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ProjectedPackageHistory_MatchesHistoricalRelationalModel(bool upgraded, bool mysql)
    {
        var options = new DbContextOptionsBuilder<SharedMigrationProofContext>();

        if (mysql)
        {
            options.UseMySql("Server=localhost;Database=unused;User ID=root;Password=unused", new MySqlServerVersion(new Version(8, 0, 0)));
        }
        else
        {
            options.UseSqlite("Data Source=:memory:");
        }

        using var context = new SharedMigrationProofContext(options.Options);
        var projected = new ModelBuilder();
        SharedMigrationProofProjection.Build(projected, context.Database.ProviderName ?? throw new InvalidOperationException(), upgraded, upgraded);
        var expected = new ModelBuilder();
        SharedMigrationProofModels.Build(expected, upgraded);
        var initializer = context.GetService<IModelRuntimeInitializer>();
        var expectedModel = initializer.Initialize((IModel)expected.Model, designTime: true);
        var projectedModel = initializer.Initialize((IModel)projected.Model, designTime: true);
        var differ = context.GetService<IMigrationsModelDiffer>();
        var differences = differ.GetDifferences(expectedModel.GetRelationalModel(), projectedModel.GetRelationalModel());
        Assert.True(differences.Count == 0, string.Join(", ", differences.OfType<AlterColumnOperation>()
            .Select(column => $"{column.Table}.{column.Name}: {string.Join(";", column.OldColumn.GetAnnotations().Select(a => $"{a.Name}={a.Value}"))} -> "
                              + string.Join(";", column.GetAnnotations().Select(a => $"{a.Name}={a.Value}")))));

        if (upgraded)
        {
            var migration = new SharedMigrationProofUpgrade { ActiveProvider = context.Database.ProviderName ?? throw new InvalidOperationException() };
            var composedModel = initializer.Initialize(migration.TargetModel, designTime: true);
            Assert.Empty(differ.GetDifferences(expectedModel.GetRelationalModel(), composedModel.GetRelationalModel()));
        }
    }

    [Fact]
    public async Task PackageAdapters_ShareApplicationHistory_UpgradeAndRollback()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(token);
        var options = new DbContextOptionsBuilder<SharedMigrationProofContext>().UseSqlite(connection).Options;
        await using var context = new SharedMigrationProofContext(options);
        var migrations = context.GetService<IMigrationsAssembly>();
        Assert.Equal(4, migrations.Migrations.Count);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("20261218000001_PackageInitial", token);
        await context.Database.ExecuteSqlRawAsync("INSERT INTO proof_rows (Id) VALUES (1)", token);
        await migrator.MigrateAsync(null, token);
        Assert.Equal(4, (await context.Database.GetAppliedMigrationsAsync(token)).Count());
        await Assert.ThrowsAsync<SqliteException>(() => context.Database.ExecuteSqlRawAsync("INSERT INTO proof_rows (Id) VALUES (0)", token));
        await migrator.MigrateAsync("20261218000001_PackageInitial", token);
        Assert.Equal(1, await context.Set<Dictionary<string, object>>("LaraSharp.ExamplePackage.PortableProofRow")
            .CountAsync(row => EF.Property<long>(row, "Id") == 1, token));
        await context.Database.ExecuteSqlRawAsync("INSERT INTO proof_rows (Id) VALUES (0)", token);
    }
}

public class SharedMigrationMySqlProofTests(MySqlTestServer server) : IClassFixture<MySqlTestServer>
{
    [Fact]
    public Task PackageAdapters_ShareHistory_UpgradeAndRollback()
        => MySqlTestDatabase.RunAsync(server, async connectionString =>
        {
            var token = TestContext.Current.CancellationToken;
            var options = new DbContextOptionsBuilder<SharedMigrationProofContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
            await using var context = new SharedMigrationProofContext(options);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync("20261218000001_PackageInitial", token);
            await context.Database.ExecuteSqlRawAsync("INSERT INTO proof_rows (Id) VALUES (1)", token);
            await migrator.MigrateAsync(null, token);
            Assert.Equal(4, (await context.Database.GetAppliedMigrationsAsync(token)).Count());
            await migrator.MigrateAsync("20261218000001_PackageInitial", token);
            Assert.Equal(1, await context.Set<Dictionary<string, object>>("LaraSharp.ExamplePackage.PortableProofRow")
                .CountAsync(row => EF.Property<long>(row, "Id") == 1, token));
        });
}

public sealed class SharedMigrationProofContext(DbContextOptions<SharedMigrationProofContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => SharedMigrationProofModels.Build(modelBuilder, true);
}

public static class SharedMigrationProofModels
{
    public static void Build(ModelBuilder modelBuilder, bool upgraded)
    {
        modelBuilder.Entity("HostRow", entity =>
        {
            entity.Property<long>("Id").ValueGeneratedNever();

            if (upgraded)
            {
                entity.Property<string>("Status");
            }

            entity.HasKey("Id");
            entity.ToTable("host_rows");
        });
        PortableProofHistoricalModels.Build(modelBuilder, upgraded);
    }
}

[DbContext(typeof(SharedMigrationProofContext))]
public sealed class SharedMigrationProofSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
        => SharedMigrationProofModels.Build(modelBuilder, true);
}

[DbContext(typeof(SharedMigrationProofContext))]
[Migration("20261218000000_HostInitial")]
public sealed class SharedMigrationProofHost : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.CreateTable("host_rows", columns => new { Id = columns.Column<long>() },
            constraints: constraints => constraints.PrimaryKey("PK_host_rows", row => row.Id));

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable("host_rows");
}

[DbContext(typeof(SharedMigrationProofContext))]
[Migration("20261218000001_PackageInitial")]
public sealed class SharedMigrationProofInitial : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var migration = new PortableProofInitial { ActiveProvider = ActiveProvider ?? throw new InvalidOperationException() };

        foreach (var operation in migration.UpOperations)
        {
            migrationBuilder.Operations.Add(operation);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        var migration = new PortableProofInitial { ActiveProvider = ActiveProvider ?? throw new InvalidOperationException() };

        foreach (var operation in migration.DownOperations)
        {
            migrationBuilder.Operations.Add(operation);
        }
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
        => SharedMigrationProofProjection.Build(modelBuilder, ActiveProvider ?? throw new InvalidOperationException(), false, false);
}

[DbContext(typeof(SharedMigrationProofContext))]
[Migration("20261218000002_HostUpgrade")]
public sealed class SharedMigrationProofHostUpgrade : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.AddColumn<string>("Status", "host_rows", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropColumn("Status", "host_rows");

    public override IModel TargetModel
    {
        get
        {
            var previous = new SharedMigrationProofInitial { ActiveProvider = ActiveProvider ?? throw new InvalidOperationException() };
            var model = (IMutableModel)previous.TargetModel;
            model.FindEntityType("HostRow")!.AddProperty("Status", typeof(string));

            return (IModel)model;
        }
    }
}

[DbContext(typeof(SharedMigrationProofContext))]
[Migration("20261218000003_PackageUpgrade")]
public sealed class SharedMigrationProofUpgrade : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var migration = new PortableProofUpgrade { ActiveProvider = ActiveProvider ?? throw new InvalidOperationException() };

        foreach (var operation in migration.UpOperations)
        {
            migrationBuilder.Operations.Add(operation);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        var migration = new PortableProofUpgrade { ActiveProvider = ActiveProvider ?? throw new InvalidOperationException() };

        foreach (var operation in migration.DownOperations)
        {
            migrationBuilder.Operations.Add(operation);
        }
    }

    public override IModel TargetModel
    {
        get
        {
            var provider = ActiveProvider ?? throw new InvalidOperationException();
            var previous = new SharedMigrationProofHostUpgrade { ActiveProvider = provider };
            var model = (IMutableModel)previous.TargetModel;
            var migration = new PortableProofUpgrade { ActiveProvider = provider };

            foreach (var operation in migration.UpOperations)
            {
                switch (operation)
                {
                    case AddColumnOperation column:
                        var property = model.FindEntityType(column.Table)!.AddProperty(column.Name, column.ClrType);
                        property.IsNullable = column.IsNullable;
                        property.SetMaxLength(column.MaxLength);

                        break;
                    case AddCheckConstraintOperation check:
                        model.FindEntityType(check.Table)!.AddCheckConstraint(check.Name, check.Sql);

                        break;
                    default:
                        throw new NotSupportedException(operation.GetType().Name);
                }
            }

            return (IModel)model;
        }
    }
}

public static class SharedMigrationProofProjection
{
    public static void Build(ModelBuilder modelBuilder, string provider, bool upgraded, bool hostUpgraded)
    {
        modelBuilder.Entity("HostRow", entity =>
        {
            entity.Property<long>("Id").ValueGeneratedNever();

            if (hostUpgraded)
            {
                entity.Property<string>("Status");
            }

            entity.HasKey("Id");
            entity.ToTable("host_rows");
        });

        var initial = new PortableProofInitial { ActiveProvider = provider };

        if (initial.UpOperations.Any(operation => operation is not CreateTableOperation))
        {
            throw new NotSupportedException("The proof only projects create-table operations in the initial migration.");
        }

        var tables = initial.UpOperations.OfType<CreateTableOperation>().ToDictionary(table => table.Name);
        var checks = new Dictionary<string, List<AddCheckConstraintOperation>>();

        if (upgraded)
        {
            var upgrade = new PortableProofUpgrade { ActiveProvider = provider };

            foreach (var operation in upgrade.UpOperations)
            {
                switch (operation)
                {
                    case AddColumnOperation column:
                        tables[column.Table].Columns.Add(column);

                        break;
                    case AddCheckConstraintOperation check:
                        if (!checks.TryGetValue(check.Table, out var tableChecks))
                        {
                            tableChecks = [];
                            checks.Add(check.Table, tableChecks);
                        }

                        tableChecks.Add(check);

                        break;
                    default:
                        throw new NotSupportedException(operation.GetType().Name);
                }
            }
        }

        foreach (var table in tables.Values)
        {
            modelBuilder.Entity(table.Name, entity =>
            {
                foreach (var column in table.Columns)
                {
                    var property = entity.Property(column.ClrType, column.Name).HasColumnName(column.Name);
                    property.IsRequired(!column.IsNullable);

                    if (column.MaxLength is { } maxLength)
                    {
                        property.HasMaxLength(maxLength);
                    }

                    if (column["Sqlite:Autoincrement"] as bool? == true || column["MySql:ValueGenerationStrategy"] is 1)
                    {
                        property.ValueGeneratedOnAdd();
                    }

                    foreach (var annotation in column.GetAnnotations())
                    {
                        property.HasAnnotation(annotation.Name, annotation.Value);
                    }
                }

                if (table.PrimaryKey is { } primaryKey)
                {
                    entity.HasKey(primaryKey.Columns).HasName(primaryKey.Name);
                }

                entity.ToTable(table.Name, mapped =>
                {
                    if (checks.TryGetValue(table.Name, out var tableChecks))
                    {
                        foreach (var check in tableChecks)
                        {
                            mapped.HasCheckConstraint(check.Name, check.Sql);
                        }
                    }
                });
            });
        }
    }
}
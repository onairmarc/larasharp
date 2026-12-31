using LaraSharp.Database.Schemas;
using System.Runtime.ExceptionServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Migration = LaraSharp.Database.Migrations.Migration;

namespace LaraSharp.ExamplePackage;

public sealed class PortableProofRow
{
    public long Id { get; init; }
    public string? Note { get; init; }
}

public sealed class PortableGeneratedRow
{
    public long Id { get; set; }
}

public sealed class PortableProofContext(DbContextOptions<PortableProofContext> options) : DbContext(options)
{
    private IAsyncDisposable? _designTimeScope;
    private IAsyncDisposable? _designTimeHost;
    private bool _resourcesAttached;
    private bool _disposalStarted;

    public void AttachDesignTimeResources(IAsyncDisposable scope, IAsyncDisposable host)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(host);

        if (_resourcesAttached || _disposalStarted)
        {
            throw new InvalidOperationException("Design-time resources cannot be attached more than once or after disposal.");
        }

        _resourcesAttached = true;
        _designTimeScope = scope;
        _designTimeHost = host;
    }

    public override void Dispose()
        => DisposeResourcesAsync(false).AsTask().GetAwaiter().GetResult();

    public override ValueTask DisposeAsync()
        => DisposeResourcesAsync(true);

    private async ValueTask DisposeResourcesAsync(bool asynchronous)
    {
        _disposalStarted = true;
        List<Exception> failures = [];

        try
        {
            if (asynchronous)
            {
                await base.DisposeAsync();
            }
            else
            {
                base.Dispose();
            }
        }
        catch (Exception error)
        {
            failures.Add(error);
        }

        var scope = Interlocked.Exchange(ref _designTimeScope, null);
        var host = Interlocked.Exchange(ref _designTimeHost, null);

        foreach (var resource in new[] { scope, host })
        {
            if (resource is null)
            {
                continue;
            }

            try
            {
                await resource.DisposeAsync();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
        }

        if (failures.Count == 1)
        {
            ExceptionDispatchInfo.Capture(failures[0]).Throw();
        }

        if (failures.Count > 1)
        {
            throw new AggregateException(failures);
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
        => ConfigureModel(builder);

    public static void ConfigureModel(ModelBuilder builder)
    {
        builder.Entity<PortableProofRow>(entity =>
        {
            entity.ToTable("proof_rows", table => table.HasCheckConstraint("CK_proof_positive", "Id > 0"));
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.Note).HasMaxLength(100);
        });
        builder.Entity<PortableGeneratedRow>(entity =>
        {
            entity.ToTable("proof_generated");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).HasColumnName("id").ValueGeneratedOnAdd();
        });
    }
}

public static class PortableProofHistoricalModels
{
    private const int MySqlIdentityColumn = 1;

    public static void Build(ModelBuilder builder, bool secondVersion)
    {
        builder.Entity("LaraSharp.ExamplePackage.PortableProofRow", entity =>
        {
            entity.Property<long>("Id").ValueGeneratedNever();

            if (secondVersion)
            {
                entity.Property<string>("Note").HasMaxLength(100);
                entity.ToTable("proof_rows", table => table.HasCheckConstraint("CK_proof_positive", "Id > 0"));
            }
            else
            {
                entity.ToTable("proof_rows");
            }

            entity.HasKey("Id");
        });
        builder.Entity("LaraSharp.ExamplePackage.PortableGeneratedRow", entity =>
        {
            entity.Property<long>("Id").HasColumnName("id").ValueGeneratedOnAdd()
                .HasAnnotation("MySql:ValueGenerationStrategy", MySqlIdentityColumn);
            entity.HasKey("Id");
            entity.ToTable("proof_generated");
        });
    }
}

[DbContext(typeof(PortableProofContext))]
public sealed class PortableProofSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
        => PortableProofHistoricalModels.Build(modelBuilder, true);
}

[DbContext(typeof(PortableProofContext))]
[Microsoft.EntityFrameworkCore.Migrations.Migration("20261217000000_ProofInitial")]
public sealed class PortableProofInitial : Migration
{
    protected override void Up(Schema schema)
    {
        schema.Create("proof_rows", table =>
        {
            table.Long("Id");
            table.NativeOperation.PrimaryKey = new AddPrimaryKeyOperation
            {
                Name = "PK_proof_rows", Table = "proof_rows", Columns = ["Id"]
            };
        });
        schema.Create("proof_generated", table => table.Id());
    }

    public override void Down(Schema schema)
    {
        schema.Drop("proof_generated");
        schema.Drop("proof_rows");
    }
    protected override void BuildTargetModel(ModelBuilder builder)
        => PortableProofHistoricalModels.Build(builder, false);
}

[DbContext(typeof(PortableProofContext))]
[Microsoft.EntityFrameworkCore.Migrations.Migration("20261217000001_ProofUpgrade")]
public sealed class PortableProofUpgrade : Migration
{
    protected override void Up(Schema schema)
    {
        schema.NativeBuilder.AddColumn<string>("Note", "proof_rows", maxLength: 100, nullable: true);
        schema.NativeBuilder.AddCheckConstraint("CK_proof_positive", "proof_rows", "Id > 0");
    }

    public override void Down(Schema schema)
    {
        schema.NativeBuilder.DropCheckConstraint("CK_proof_positive", "proof_rows");
        schema.Table("proof_rows", table => table.DropColumn("Note"));
    }

    protected override void BuildTargetModel(ModelBuilder builder)
        => PortableProofHistoricalModels.Build(builder, true);
}
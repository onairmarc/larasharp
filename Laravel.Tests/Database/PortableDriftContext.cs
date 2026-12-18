using Laravel.ExamplePackage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Laravel.Tests.Database;

public sealed class PortableDriftContext(DbContextOptions<PortableDriftContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<PortableProofRow>(entity =>
        {
            entity.ToTable("proof_rows", table => table.HasCheckConstraint("CK_proof_positive", "Id > 0"));
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.Note).HasMaxLength(100);
            entity.Property<string>("Extra");
        });
        builder.Entity<PortableGeneratedRow>(entity =>
        {
            entity.ToTable("proof_generated");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).HasColumnName("id").ValueGeneratedOnAdd();
        });
    }
}

[DbContext(typeof(PortableDriftContext))]
public sealed class PortableDriftSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => PortableProofHistoricalModels.Build(modelBuilder, true);
}

[DbContext(typeof(PortableDriftContext))]
[Migration("20261217000000_ProofDrift")]
public sealed class PortableDriftMigration : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
    }
}

using Laravel.ExamplePackage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Laravel.Tests.Database;

public sealed class PortableDriftContext(DbContextOptions<PortableDriftContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        PortableProofContext.ConfigureModel(builder);
        builder.Entity<PortableProofRow>().Property<string>("Extra");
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

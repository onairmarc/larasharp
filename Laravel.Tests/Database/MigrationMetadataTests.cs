using Laravel.Database.Migrations;
using Laravel.Database.Models;
using Xunit;

namespace Laravel.Tests.Database;

public class MigrationMetadataTests
{
    [Theory]
    [InlineData(typeof(MigrationVersionAttribute), AttributeTargets.Class, false, false)]
    [InlineData(typeof(MigrationMaintenanceAttribute), AttributeTargets.Class, false, false)]
    [InlineData(typeof(MigrationProfileAttribute), AttributeTargets.Class, false, false)]
    [InlineData(typeof(MigrationTraitAttribute), AttributeTargets.Class, false, false)]
    [InlineData(typeof(GeneratedMigrationAttribute), AttributeTargets.Class, false, false)]
    [InlineData(typeof(MigrationTagsAttribute), AttributeTargets.Class | AttributeTargets.Interface, true, true)]
    [InlineData(typeof(GeneratedMigrationMetadataAttribute), AttributeTargets.Assembly, true, true)]
    public void AttributeUsage_Declaration_RestrictsTargetsAndMultiplicity(
        Type type, AttributeTargets targets, bool allowMultiple, bool inherited)
    {
        var usage = Assert.IsType<AttributeUsageAttribute>(Attribute.GetCustomAttribute(type, typeof(AttributeUsageAttribute)));
        Assert.Equal(targets, usage.ValidOn);
        Assert.Equal(allowMultiple, usage.AllowMultiple);
        Assert.Equal(inherited, usage.Inherited);
    }

    [Fact]
    public void Metadata_Values_ArePreserved()
    {
        var version = new MigrationVersionAttribute(42)
        {
            Description = "change",
            TransactionBehavior = MigrationTransactionBehavior.None,
            IsBreakingChange = true
        };
        var maintenance = new MigrationMaintenanceAttribute(MigrationStage.BeforeProfiles)
        {
            TransactionBehavior = MigrationTransactionBehavior.None
        };
        var tags = new MigrationTagsAttribute(MigrationTagBehavior.RequireAny, "one", "two");
        var generated = new GeneratedMigrationMetadataAttribute(typeof(MigrationMetadataTests), 3, "users")
        {
            Wrapper = typeof(MigrationMetadataTests)
        };

        Assert.Equal(42, version.Version);
        Assert.Equal("change", version.Description);
        Assert.Equal(MigrationTransactionBehavior.None, version.TransactionBehavior);
        Assert.True(version.IsBreakingChange);
        Assert.Equal(MigrationStage.BeforeProfiles, maintenance.Stage);
        Assert.Equal(MigrationTransactionBehavior.None, maintenance.TransactionBehavior);
        Assert.Equal("profile", new MigrationProfileAttribute("profile").Name);
        Assert.Equal(MigrationTagBehavior.RequireAny, tags.Behavior);
        Assert.Equal(["one", "two"], tags.Tags);
        Assert.Equal("trait", new MigrationTraitAttribute("trait", 7).Name);
        Assert.Equal(7, new MigrationTraitAttribute("trait", 7).Value);
        Assert.Null(new MigrationTraitAttribute("trait").Value);
        Assert.Equal(typeof(MigrationMetadataTests), new GeneratedMigrationAttribute(typeof(MigrationMetadataTests)).Declaration);
        Assert.Equal(typeof(MigrationMetadataTests), generated.Declaration);
        Assert.Equal(3, generated.Version);
        Assert.Equal(["users"], generated.Tables);
        Assert.Equal(typeof(MigrationMetadataTests), generated.Wrapper);
        Assert.Equal(["Integer", "Uuid", "Ulid"], Enum.GetNames<ModelKeyType>());
    }

    [Fact]
    public void Metadata_Defaults_ArePreserved()
    {
        var version = new MigrationVersionAttribute(0);
        Assert.Null(version.Description);
        Assert.Equal(MigrationTransactionBehavior.Default, version.TransactionBehavior);
        Assert.False(version.IsBreakingChange);
        Assert.Equal(MigrationTransactionBehavior.Default, new MigrationMaintenanceAttribute(MigrationStage.BeforeAll).TransactionBehavior);
        Assert.Empty(new MigrationTagsAttribute(MigrationTagBehavior.RequireAll).Tags);
        Assert.Null(new GeneratedMigrationMetadataAttribute(typeof(MigrationMetadataTests), 0).Wrapper);
    }
}

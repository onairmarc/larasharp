using Laravel.Database;
using Laravel.Tests.TestSupport;
using System.Reflection;
using Xunit;

namespace Laravel.Tests;

public class DeclarationParityTests
{
    [Theory]
    [InlineData(typeof(FluentMigrator.AutoReversingMigration), "")]
    [InlineData(typeof(FluentMigrator.ForwardOnlyMigration), "")]
    [InlineData(typeof(FluentMigrator.AutoScriptMigration), "IEnumerable`1")]
    [InlineData(typeof(AutoReversingMigration), "")]
    [InlineData(typeof(ForwardOnlyMigration), "")]
    [InlineData(typeof(AutoScriptMigration), "")]
    public void DeclarationForms_ProtectedConstructorInventory_IsComplete(Type type, string inventory)
    {
        var constructors = type.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance);
        var constructor = Assert.Single(constructors);
        var actual = string.Join(",", constructor.GetParameters().Select(parameter => parameter.ParameterType.Name));

        Assert.Equal(inventory, actual);
    }

    [Theory]
    [InlineData(typeof(FluentMigrator.AutoReversingMigration), "Down|GetDownExpressions")]
    [InlineData(typeof(FluentMigrator.ForwardOnlyMigration), "Down")]
    [InlineData(typeof(FluentMigrator.AutoScriptMigration), "Up|Down")]
    [InlineData(typeof(AutoReversingMigration), "Down")]
    [InlineData(typeof(ForwardOnlyMigration), "Down")]
    [InlineData(typeof(AutoScriptMigration), "Up|Down")]
    public void DeclarationForms_DeclaredMethodInventory_IsComplete(Type type, string inventory)
    {
        var expected = inventory.Split('|').Order(StringComparer.Ordinal).ToArray();
        var actual = type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public)
            .Select(method => method.Name).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void TimestampedConstructors_PinnedOptions_HaveOwnedEquivalent(bool seconds, bool transaction, bool description)
    {
        var native = (seconds, transaction, description) switch
        {
            (false, false, false) => new FluentMigrator.TimestampedMigrationAttribute(2026, 12, 10, 8, 9),
            (false, false, true) => new FluentMigrator.TimestampedMigrationAttribute(2026, 12, 10, 8, 9, "example"),
            (false, true, false) => new FluentMigrator.TimestampedMigrationAttribute(2026, 12, 10, 8, 9, FluentMigrator.TransactionBehavior.None),
            (false, true, true) => new FluentMigrator.TimestampedMigrationAttribute(2026, 12, 10, 8, 9, FluentMigrator.TransactionBehavior.None, "example"),
            (true, false, false) => new FluentMigrator.TimestampedMigrationAttribute(2026, 12, 10, 8, 9, 7),
            (true, false, true) => new FluentMigrator.TimestampedMigrationAttribute(2026, 12, 10, 8, 9, 7, "example"),
            (true, true, false) => new FluentMigrator.TimestampedMigrationAttribute(2026, 12, 10, 8, 9, 7, FluentMigrator.TransactionBehavior.None),
            _ => new FluentMigrator.TimestampedMigrationAttribute(2026, 12, 10, 8, 9, 7, FluentMigrator.TransactionBehavior.None, "example")
        };
        var owned = seconds
            ? new TimestampedMigrationAttribute(2026, 12, 10, 8, 9, 7, "example-id")
            : new TimestampedMigrationAttribute(2026, 12, 10, 8, 9, "example-id");
        owned.Description = description ? "example" : null;
        owned.TransactionBehavior = transaction ? MigrationTransactionBehavior.None : MigrationTransactionBehavior.Default;

        Assert.Equal(native.Version, owned.Version);
        Assert.Equal(native.Description, owned.Description);
        Assert.Equal((int)native.TransactionBehavior, (int)owned.TransactionBehavior);
    }

    [Theory]
    [InlineData(typeof(FluentMigrator.MigrationAttribute), "Version|TransactionBehavior|Description|BreakingChange")]
    [InlineData(typeof(FluentMigrator.TimestampedMigrationAttribute), "")]
    [InlineData(typeof(FluentMigrator.TagsAttribute), "Behavior|TagNames")]
    [InlineData(typeof(FluentMigrator.MigrationTraitAttribute), "Name|Value")]
    [InlineData(typeof(FluentMigrator.MaintenanceAttribute), "Stage|TransactionBehavior")]
    [InlineData(typeof(FluentMigrator.ProfileAttribute), "ProfileName")]
    public void DeclarationMetadata_PinnedProperties_InventoryIsComplete(Type type, string inventory)
    {
        var expected = inventory.Split('|', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray();
        var actual = type.GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public)
            .Select(property => property.Name).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(typeof(FluentMigrator.MigrationAttribute), "Int64,String|Int64,TransactionBehavior,String")]
    [InlineData(typeof(FluentMigrator.TimestampedMigrationAttribute),
        "UInt16,UInt16,UInt16,UInt16,UInt16|UInt16,UInt16,UInt16,UInt16,UInt16,UInt16|" +
        "UInt16,UInt16,UInt16,UInt16,UInt16,String|UInt16,UInt16,UInt16,UInt16,UInt16,UInt16,String|" +
        "UInt16,UInt16,UInt16,UInt16,UInt16,TransactionBehavior|UInt16,UInt16,UInt16,UInt16,UInt16,UInt16,TransactionBehavior|" +
        "UInt16,UInt16,UInt16,UInt16,UInt16,TransactionBehavior,String|UInt16,UInt16,UInt16,UInt16,UInt16,UInt16,TransactionBehavior,String")]
    [InlineData(typeof(FluentMigrator.TagsAttribute),
        "TagBehavior,String[]|String[]|String|String,String|String,String,String|String,String,String,String")]
    [InlineData(typeof(FluentMigrator.MigrationTraitAttribute), "String|String,Object")]
    [InlineData(typeof(FluentMigrator.MaintenanceAttribute), "MigrationStage|MigrationStage,TransactionBehavior")]
    [InlineData(typeof(FluentMigrator.ProfileAttribute), "String")]
    [InlineData(typeof(MigrationVersionAttribute), "Int64,String")]
    [InlineData(typeof(TimestampedMigrationAttribute),
        "UInt16,UInt16,UInt16,UInt16,UInt16,String|UInt16,UInt16,UInt16,UInt16,UInt16,UInt16,String")]
    [InlineData(typeof(MigrationTagsAttribute), "String[]|MigrationTagBehavior,String[]")]
    [InlineData(typeof(MigrationTraitAttribute), "String,Object")]
    [InlineData(typeof(MigrationMaintenanceAttribute), "MigrationStage")]
    [InlineData(typeof(MigrationProfileAttribute), "String")]
    public void DeclarationConstructors_PinnedAndOwnedInventory_IsComplete(Type type, string inventory)
    {
        var expected = inventory.Split('|').Order(StringComparer.Ordinal).ToArray();
        var actual = type.GetConstructors()
            .Select(constructor => string.Join(",", constructor.GetParameters().Select(parameter => parameter.ParameterType.Name)))
            .Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void DeclarationConstructors_Options_MatchPinnedMetadata()
    {
        var nativeTags = new FluentMigrator.TagsAttribute(FluentMigrator.TagBehavior.RequireAny, "one", "two");
        var ownedTags = new MigrationTagsAttribute(MigrationTagBehavior.RequireAny, "one", "two");
        var nativeTrait = new FluentMigrator.MigrationTraitAttribute("role", "reader");
        var ownedTrait = new MigrationTraitAttribute("role", "reader");
        var nativeMaintenance = new FluentMigrator.MaintenanceAttribute(
            FluentMigrator.MigrationStage.BeforeEach, FluentMigrator.TransactionBehavior.None);
        var ownedMaintenance = new MigrationMaintenanceAttribute(MigrationStage.BeforeEach)
        {
            TransactionBehavior = MigrationTransactionBehavior.None
        };

        Assert.Equal(nativeTags.TagNames, ownedTags.Tags);
        Assert.Equal((int)nativeTags.Behavior, (int)ownedTags.Behavior);
        Assert.Equal(nativeTrait.Name, ownedTrait.Name);
        Assert.Equal(nativeTrait.Value, ownedTrait.Value);
        Assert.Equal((int)nativeMaintenance.Stage, (int)ownedMaintenance.Stage);
        Assert.Equal((int)nativeMaintenance.TransactionBehavior, (int)ownedMaintenance.TransactionBehavior);
    }

    [Theory]
    [InlineData(typeof(FluentMigrator.AutoReversingMigration), typeof(AutoReversingMigration))]
    [InlineData(typeof(FluentMigrator.ForwardOnlyMigration), typeof(ForwardOnlyMigration))]
    [InlineData(typeof(FluentMigrator.AutoScriptMigration), typeof(AutoScriptMigration))]
    public void DeclarationForms_PinnedBases_HaveOwnedMigrationBase(Type native, Type owned)
    {
        Assert.True(native.IsAbstract);
        Assert.True(owned.IsAbstract);
        Assert.True(typeof(Migration).IsAssignableFrom(owned));
    }

    [Theory]
    [InlineData(MigrationStage.BeforeAll, FluentMigrator.MigrationStage.BeforeAll)]
    [InlineData(MigrationStage.BeforeEach, FluentMigrator.MigrationStage.BeforeEach)]
    [InlineData(MigrationStage.AfterEach, FluentMigrator.MigrationStage.AfterEach)]
    [InlineData(MigrationStage.BeforeProfiles, FluentMigrator.MigrationStage.BeforeProfiles)]
    [InlineData(MigrationStage.AfterAll, FluentMigrator.MigrationStage.AfterAll)]
    public void MaintenanceStage_PinnedValues_Match(MigrationStage owned, FluentMigrator.MigrationStage native)
    {
        Assert.Equal((int)native, (int)owned);
    }

    [Theory]
    [InlineData(MigrationTagBehavior.RequireAll, FluentMigrator.TagBehavior.RequireAll)]
    [InlineData(MigrationTagBehavior.RequireAny, FluentMigrator.TagBehavior.RequireAny)]
    public void TagBehavior_PinnedValues_Match(MigrationTagBehavior owned, FluentMigrator.TagBehavior native)
    {
        Assert.Equal((int)native, (int)owned);
    }

    [Theory]
    [InlineData(typeof(FluentMigrator.MigrationAttribute), "Version", typeof(MigrationVersionAttribute), "Version")]
    [InlineData(typeof(FluentMigrator.MigrationAttribute), "Description", typeof(MigrationVersionAttribute), "Description")]
    [InlineData(typeof(FluentMigrator.MigrationAttribute), "TransactionBehavior", typeof(MigrationVersionAttribute), "TransactionBehavior")]
    [InlineData(typeof(FluentMigrator.MigrationAttribute), "BreakingChange", typeof(MigrationVersionAttribute), "IsBreakingChange")]
    [InlineData(typeof(FluentMigrator.TagsAttribute), "Behavior", typeof(MigrationTagsAttribute), "Behavior")]
    [InlineData(typeof(FluentMigrator.TagsAttribute), "TagNames", typeof(MigrationTagsAttribute), "Tags")]
    [InlineData(typeof(FluentMigrator.MigrationTraitAttribute), "Name", typeof(MigrationTraitAttribute), "Name")]
    [InlineData(typeof(FluentMigrator.MigrationTraitAttribute), "Value", typeof(MigrationTraitAttribute), "Value")]
    [InlineData(typeof(FluentMigrator.MaintenanceAttribute), "Stage", typeof(MigrationMaintenanceAttribute), "Stage")]
    [InlineData(typeof(FluentMigrator.MaintenanceAttribute), "TransactionBehavior", typeof(MigrationMaintenanceAttribute), "TransactionBehavior")]
    [InlineData(typeof(FluentMigrator.ProfileAttribute), "ProfileName", typeof(MigrationProfileAttribute), "Name")]
    public void DeclarationMetadata_PinnedMembers_HaveOwnedProperties(Type native, string nativeMember, Type owned, string ownedMember)
    {
        Assert.NotNull(native.GetProperty(nativeMember));
        Assert.NotNull(owned.GetProperty(ownedMember));
    }

    [Theory]
    [InlineData(typeof(MigrationVersionAttribute))]
    [InlineData(typeof(TimestampedMigrationAttribute))]
    [InlineData(typeof(MigrationTagsAttribute))]
    [InlineData(typeof(MigrationTraitAttribute))]
    [InlineData(typeof(MigrationMaintenanceAttribute))]
    [InlineData(typeof(MigrationProfileAttribute))]
    [InlineData(typeof(AutoReversingMigration))]
    [InlineData(typeof(ForwardOnlyMigration))]
    [InlineData(typeof(AutoScriptMigration))]
    public void DeclarationContracts_PublicSignatures_DoNotExposeNativeTypes(Type declaration)
    {
        var types = MigrationSignatureTypes.PublicSignatures(declaration).SelectMany(MigrationSignatureTypes.Expand);

        Assert.DoesNotContain(types, type => type.Namespace?.StartsWith("FluentMigrator", StringComparison.Ordinal) == true);
    }
}

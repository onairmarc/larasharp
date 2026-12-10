using System.Reflection;
using Laravel.Database;
using Xunit;

namespace Laravel.Tests;

public class MigrationMetadataInventoryTests
{
    private static readonly (Type Native, string NativeMember, Type Owned, string OwnedMember)[] Properties =
    [
        (typeof(FluentMigrator.MigrationAttribute), "Version", typeof(MigrationVersionAttribute), "Version"),
        (typeof(FluentMigrator.MigrationAttribute), "Description", typeof(MigrationVersionAttribute), "Description"),
        (typeof(FluentMigrator.MigrationAttribute), "TransactionBehavior", typeof(MigrationVersionAttribute), "TransactionBehavior"),
        (typeof(FluentMigrator.MigrationAttribute), "BreakingChange", typeof(MigrationVersionAttribute), "IsBreakingChange"),
        (typeof(FluentMigrator.TagsAttribute), "Behavior", typeof(MigrationTagsAttribute), "Behavior"),
        (typeof(FluentMigrator.TagsAttribute), "TagNames", typeof(MigrationTagsAttribute), "Tags"),
        (typeof(FluentMigrator.MigrationTraitAttribute), "Name", typeof(MigrationTraitAttribute), "Name"),
        (typeof(FluentMigrator.MigrationTraitAttribute), "Value", typeof(MigrationTraitAttribute), "Value"),
        (typeof(FluentMigrator.MaintenanceAttribute), "Stage", typeof(MigrationMaintenanceAttribute), "Stage"),
        (typeof(FluentMigrator.MaintenanceAttribute), "TransactionBehavior", typeof(MigrationMaintenanceAttribute), "TransactionBehavior"),
        (typeof(FluentMigrator.ProfileAttribute), "ProfileName", typeof(MigrationProfileAttribute), "Name")
    ];

    [Fact]
    public void MetadataProperties_AllPinnedPropertiesHaveRecordedOwnedTargets()
    {
        Type[] nativeTypes =
        [
            typeof(FluentMigrator.MigrationAttribute), typeof(FluentMigrator.TimestampedMigrationAttribute),
            typeof(FluentMigrator.TagsAttribute), typeof(FluentMigrator.MigrationTraitAttribute),
            typeof(FluentMigrator.MaintenanceAttribute), typeof(FluentMigrator.ProfileAttribute)
        ];
        var required = nativeTypes.SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(property => (Native: type, NativeMember: property.Name))).ToHashSet();
        var recorded = Properties.Select(entry => (entry.Native, entry.NativeMember)).ToHashSet();

        Assert.Equal(Properties.Length, recorded.Count);
        Assert.Empty(required.Except(recorded));
        Assert.Empty(recorded.Except(required));
        foreach (var (native, nativeMember, owned, ownedMember) in Properties)
        {
            Assert.NotNull(native.GetProperty(nativeMember));
            Assert.NotNull(owned.GetProperty(ownedMember));
        }

        var omitted = (typeof(FluentMigrator.MigrationAttribute), "Version");
        recorded.Remove(omitted);
        Assert.Contains(omitted, required.Except(recorded));
    }
}

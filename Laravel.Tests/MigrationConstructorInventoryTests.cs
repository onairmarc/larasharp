using Laravel.Database;
using Xunit;
using NativeMigration = FluentMigrator.MigrationAttribute;
using NativeTimestamp = FluentMigrator.TimestampedMigrationAttribute;
using NativeTags = FluentMigrator.TagsAttribute;
using NativeTrait = FluentMigrator.MigrationTraitAttribute;
using NativeMaintenance = FluentMigrator.MaintenanceAttribute;
using NativeProfile = FluentMigrator.ProfileAttribute;
using NativeTransaction = FluentMigrator.TransactionBehavior;
using NativeStage = FluentMigrator.MigrationStage;
using NativeTagBehavior = FluentMigrator.TagBehavior;

namespace Laravel.Tests;

public class MigrationConstructorInventoryTests
{
    private static readonly (Type Native, Type[] Parameters, Type Owned, Type[] OwnedParameters)[] Constructors =
    [
        (typeof(NativeMigration), [typeof(long), typeof(string)], typeof(MigrationVersionAttribute), [typeof(long), typeof(string)]),
        (typeof(NativeMigration), [typeof(long), typeof(NativeTransaction), typeof(string)], typeof(MigrationVersionAttribute), [typeof(long), typeof(string)]),
        (typeof(NativeTimestamp), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort)],
            typeof(TimestampedMigrationAttribute), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(string)]),
        (typeof(NativeTimestamp), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(string)],
            typeof(TimestampedMigrationAttribute), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(string)]),
        (typeof(NativeTimestamp), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(NativeTransaction)],
            typeof(TimestampedMigrationAttribute), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(string)]),
        (typeof(NativeTimestamp), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(NativeTransaction), typeof(string)],
            typeof(TimestampedMigrationAttribute), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(string)]),
        (typeof(NativeTimestamp), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort)],
            typeof(TimestampedMigrationAttribute), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(string)]),
        (typeof(NativeTimestamp), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(string)],
            typeof(TimestampedMigrationAttribute), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(string)]),
        (typeof(NativeTimestamp), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(NativeTransaction)],
            typeof(TimestampedMigrationAttribute), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(string)]),
        (typeof(NativeTimestamp), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(NativeTransaction), typeof(string)],
            typeof(TimestampedMigrationAttribute), [typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(ushort), typeof(string)]),
        (typeof(NativeTags), [typeof(NativeTagBehavior), typeof(string[])], typeof(MigrationTagsAttribute), [typeof(MigrationTagBehavior), typeof(string[])]),
        (typeof(NativeTags), [typeof(string[])], typeof(MigrationTagsAttribute), [typeof(string[])]),
        (typeof(NativeTags), [typeof(string)], typeof(MigrationTagsAttribute), [typeof(string[])]),
        (typeof(NativeTags), [typeof(string), typeof(string)], typeof(MigrationTagsAttribute), [typeof(string[])]),
        (typeof(NativeTags), [typeof(string), typeof(string), typeof(string)], typeof(MigrationTagsAttribute), [typeof(string[])]),
        (typeof(NativeTags), [typeof(string), typeof(string), typeof(string), typeof(string)], typeof(MigrationTagsAttribute), [typeof(string[])]),
        (typeof(NativeTrait), [typeof(string)], typeof(MigrationTraitAttribute), [typeof(string), typeof(object)]),
        (typeof(NativeTrait), [typeof(string), typeof(object)], typeof(MigrationTraitAttribute), [typeof(string), typeof(object)]),
        (typeof(NativeMaintenance), [typeof(NativeStage)], typeof(MigrationMaintenanceAttribute), [typeof(MigrationStage)]),
        (typeof(NativeMaintenance), [typeof(NativeStage), typeof(NativeTransaction)], typeof(MigrationMaintenanceAttribute), [typeof(MigrationStage)]),
        (typeof(NativeProfile), [typeof(string)], typeof(MigrationProfileAttribute), [typeof(string)])
    ];

    [Fact]
    public void DeclarationConstructors_AllPinnedOverloadsHaveRecordedOwnedTargets()
    {
        Type[] nativeTypes = [typeof(NativeMigration), typeof(NativeTimestamp), typeof(NativeTags), typeof(NativeTrait), typeof(NativeMaintenance), typeof(NativeProfile)];
        var required = nativeTypes.SelectMany(type => type.GetConstructors()).ToHashSet();
        var recorded = Constructors.Select(entry => entry.Native.GetConstructor(entry.Parameters)).ToArray();

        Assert.DoesNotContain(recorded, constructor => constructor is null);
        Assert.Equal(Constructors.Length, recorded.Distinct().Count());
        Assert.Empty(required.Except(recorded));
        foreach (var entry in Constructors)
            Assert.NotNull(entry.Owned.GetConstructor(entry.OwnedParameters));

        var omitted = typeof(NativeTags).GetConstructor([typeof(string)])!;
        Assert.Contains(omitted, required.Except(recorded.Where(constructor => constructor != omitted)));
    }
}

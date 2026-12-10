using FluentMigrator.Builders.Create.Index;
using FluentMigrator.Model;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class CreateIndexParityTests
{
    [Fact]
    public void IndexDirection_PinnedValues_MatchOwnedEnum()
    {
        Assert.Equal(Enum.GetNames<Direction>(), Enum.GetNames<MigrationIndexDirection>());
        Assert.Equal(Enum.GetValues<Direction>().Select(value => (int)value),
            Enum.GetValues<MigrationIndexDirection>().Select(value => (int)value));
    }

    internal static readonly IReadOnlyDictionary<Type, Type> Mapping = new Dictionary<Type, Type>
        {
            [typeof(ICreateIndexForTableSyntax)] = typeof(MigrationCreateIndexForTable),
            [typeof(ICreateIndexOnColumnOrInSchemaSyntax)] = typeof(MigrationCreateIndexOnColumnOrInSchema),
            [typeof(ICreateIndexOnColumnSyntax)] = typeof(MigrationCreateIndexOnColumn),
            [typeof(ICreateIndexColumnOptionsSyntax)] = typeof(MigrationCreateIndexColumnOptions),
            [typeof(ICreateIndexMoreColumnOptionsSyntax)] = typeof(MigrationCreateIndexMoreColumnOptions),
            [typeof(ICreateIndexColumnUniqueOptionsSyntax)] = typeof(MigrationCreateIndexColumnUniqueOptions),
            [typeof(ICreateIndexOptionsSyntax)] = typeof(MigrationCreateIndexOptions),
            [typeof(IndexColumnDefinition)] = typeof(MigrationIndexColumn),
            [typeof(string)] = typeof(string)
        };

    internal static readonly (Type NativeTarget, Type LaravelStage, string Member, Type[] Parameters)[] MemberInventory =
        [
            (typeof(ICreateIndexForTableSyntax), typeof(MigrationCreateIndexForTable), nameof(MigrationCreateIndexForTable.OnTable), [typeof(string)]),
            (typeof(ICreateIndexOnColumnOrInSchemaSyntax), typeof(MigrationCreateIndexOnColumnOrInSchema),
                nameof(MigrationCreateIndexOnColumnOrInSchema.InSchema), [typeof(string)]),
            (typeof(ICreateIndexOnColumnSyntax), typeof(MigrationCreateIndexOnColumn), nameof(MigrationCreateIndexOnColumn.OnColumn), [typeof(string)]),
            (typeof(ICreateIndexOnColumnSyntax), typeof(MigrationCreateIndexOnColumn), nameof(MigrationCreateIndexOnColumn.WithOptions), []),
            (typeof(ICreateIndexColumnOptionsSyntax), typeof(MigrationCreateIndexColumnOptions), nameof(MigrationCreateIndexColumnOptions.Ascending), []),
            (typeof(ICreateIndexColumnOptionsSyntax), typeof(MigrationCreateIndexColumnOptions), nameof(MigrationCreateIndexColumnOptions.Descending), []),
            (typeof(ICreateIndexColumnOptionsSyntax), typeof(MigrationCreateIndexColumnOptions), nameof(MigrationCreateIndexColumnOptions.Unique), []),
            (typeof(ICreateIndexMoreColumnOptionsSyntax), typeof(MigrationCreateIndexMoreColumnOptions), "get_CurrentColumn", []),
            (typeof(ICreateIndexColumnUniqueOptionsSyntax), typeof(MigrationCreateIndexColumnUniqueOptions), "get_CurrentColumn", []),
            (typeof(ICreateIndexOptionsSyntax), typeof(MigrationCreateIndexOptions), nameof(MigrationCreateIndexOptions.Unique), []),
            (typeof(ICreateIndexOptionsSyntax), typeof(MigrationCreateIndexOptions), nameof(MigrationCreateIndexOptions.NonClustered), []),
            (typeof(ICreateIndexOptionsSyntax), typeof(MigrationCreateIndexOptions), nameof(MigrationCreateIndexOptions.Clustered), [])
        ];

    [Fact]
    public void IndexStages_PinnedMembers_HaveOwnedSignatures()
    {
        var mapping = Mapping;
        var inventory = MemberInventory;
        Assert.Equal(mapping.Keys.Where(type => type.IsInterface).Sum(type => type.GetMethods().Length), inventory.Length);
        Assert.Distinct(inventory.Select(entry => entry.NativeTarget.GetMethod(entry.Member, entry.Parameters)));
        foreach (var (nativeTarget, laravelStage, member, parameters) in inventory)
        {
            Assert.Equal(mapping[nativeTarget], laravelStage);
            Assert.NotNull(nativeTarget.GetMethod(member, parameters));
            Assert.NotNull(laravelStage.GetMethod(member, parameters));
        }

        Assert.Empty(SchemaStageReachability.Unmapped(typeof(ICreateIndexForTableSyntax), mapping));
        var incomplete = mapping.Where(pair => pair.Key != typeof(ICreateIndexColumnOptionsSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(ICreateIndexColumnOptionsSyntax), SchemaStageReachability.Unmapped(typeof(ICreateIndexForTableSyntax), incomplete));

        foreach (var (native, owned) in mapping.Where(pair => pair.Key.IsInterface))
        {
            var nativeMethods = native.GetMethods();
            var ownedMethods = owned.GetMethods();
            Assert.Equal(nativeMethods.Length, ownedMethods.Length);
            foreach (var method in nativeMethods)
            {
                var parameterTypes = method.GetParameters().Select(parameter => mapping[parameter.ParameterType]).ToArray();
                var equivalent = owned.GetMethod(method.Name, parameterTypes);
                Assert.NotNull(equivalent);
                Assert.Equal(mapping[method.ReturnType], equivalent.ReturnType);
            }
        }
    }
}

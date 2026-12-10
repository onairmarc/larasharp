using FluentMigrator.Builders;
using FluentMigrator.Builders.Rename;
using FluentMigrator.Builders.Rename.Column;
using FluentMigrator.Builders.Rename.Table;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class RenameStageParityTests
{
    internal static readonly IReadOnlyDictionary<Type, Type> Mapping = new Dictionary<Type, Type>
    {
            [typeof(IRenameExpressionRoot)] = typeof(MigrationRename),
            [typeof(IRenameTableToOrInSchemaSyntax)] = typeof(RenameTableToOrInSchema),
            [typeof(IRenameTableToSyntax)] = typeof(RenameTableTo),
            [typeof(IInSchemaSyntax)] = typeof(RenameInSchema),
            [typeof(IRenameColumnTableSyntax)] = typeof(RenameColumnTable),
            [typeof(IRenameColumnToOrInSchemaSyntax)] = typeof(RenameColumnToOrInSchema),
            [typeof(IRenameColumnToSyntax)] = typeof(RenameColumnTo),
            [typeof(string)] = typeof(string),
            [typeof(void)] = typeof(void)
    };

    internal static readonly (Type NativeTarget, Type LaravelStage, string Member)[] MemberInventory =
    [
        (typeof(IRenameExpressionRoot), typeof(MigrationRename), nameof(MigrationRename.Table)),
        (typeof(IRenameExpressionRoot), typeof(MigrationRename), nameof(MigrationRename.Column)),
        (typeof(IRenameTableToOrInSchemaSyntax), typeof(RenameTableToOrInSchema), nameof(RenameTableToOrInSchema.InSchema)),
        (typeof(IRenameTableToSyntax), typeof(RenameTableTo), nameof(RenameTableTo.To)),
        (typeof(IInSchemaSyntax), typeof(RenameInSchema), nameof(RenameInSchema.InSchema)),
        (typeof(IRenameColumnTableSyntax), typeof(RenameColumnTable), nameof(RenameColumnTable.OnTable)),
        (typeof(IRenameColumnToOrInSchemaSyntax), typeof(RenameColumnToOrInSchema), nameof(RenameColumnToOrInSchema.InSchema)),
        (typeof(IRenameColumnToSyntax), typeof(RenameColumnTo), nameof(RenameColumnTo.To))
    ];

    [Fact]
    public void RenameStages_ReachableStages_AreMapped() =>
        Assert.Empty(SchemaStageReachability.Unmapped(typeof(IRenameExpressionRoot), Mapping));

    [Fact]
    public void RenameStages_MissingReachableStage_IsDetected()
    {
        var incomplete = Mapping.Where(pair => pair.Key != typeof(IRenameColumnToSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(IRenameColumnToSyntax), SchemaStageReachability.Unmapped(typeof(IRenameExpressionRoot), incomplete));
    }

    [Fact]
    public void RenameStages_PinnedMembers_HaveOwnedSignatures()
    {
        foreach (var (native, owned) in Mapping.Where(pair => pair.Key.IsInterface))
        {
            var methods = native.GetMethods();
            Assert.Equal(methods.Length, owned.GetMethods().Length);
            foreach (var method in methods)
            {
                var parameters = method.GetParameters().Select(parameter => Mapping[parameter.ParameterType]).ToArray();
                var equivalent = owned.GetMethod(method.Name, parameters);
                Assert.NotNull(equivalent);
                Assert.Equal(Mapping[method.ReturnType], equivalent.ReturnType);
            }
        }
    }

    [Fact]
    public void RenameStages_MemberInventory_CoversEveryNativeOverload()
    {
        var nativeMethods = Mapping.Keys.Where(type => type.IsInterface)
            .SelectMany(type => type.GetMethods().Select(method => (NativeTarget: type, Member: method.Name)))
            .ToArray();
        var recordedMethods = MemberInventory.Select(entry => (entry.NativeTarget, entry.Member)).ToArray();

        Assert.Equal(nativeMethods.Length, recordedMethods.Length);
        Assert.Equal(nativeMethods.ToHashSet(), recordedMethods.ToHashSet());
        foreach (var (nativeTarget, laravelStage, member) in MemberInventory)
        {
            Assert.Equal(Mapping[nativeTarget], laravelStage);
            Assert.Single(nativeTarget.GetMethods(), method => method.Name == member);
            Assert.Single(laravelStage.GetMethods(), method => method.Name == member);
        }
    }
}

using FluentMigrator.Builders.Schema;
using FluentMigrator.Builders.Schema.Column;
using FluentMigrator.Builders.Schema.Constraint;
using FluentMigrator.Builders.Schema.Index;
using FluentMigrator.Builders.Schema.Schema;
using FluentMigrator.Builders.Schema.Sequence;
using FluentMigrator.Builders.Schema.Table;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class SchemaInspectionParityTests
{
    internal static readonly IReadOnlyDictionary<Type, Type> TypeMapping = new Dictionary<Type, Type>
    {
        [typeof(ISchemaExpressionRoot)] = typeof(MigrationSchema),
        [typeof(ISchemaSchemaSyntax)] = typeof(MigrationNamedSchema),
        [typeof(ISchemaTableSyntax)] = typeof(MigrationSchemaTable),
        [typeof(ISchemaColumnSyntax)] = typeof(MigrationSchemaColumn),
        [typeof(ISchemaIndexSyntax)] = typeof(MigrationSchemaIndex),
        [typeof(ISchemaConstraintSyntax)] = typeof(MigrationSchemaConstraint),
        [typeof(ISchemaSequenceSyntax)] = typeof(MigrationSchemaSequence),
        [typeof(string)] = typeof(string),
        [typeof(bool)] = typeof(bool)
    };

    internal static readonly (Type NativeTarget, Type LaravelStage, string Member)[] MemberInventory =
    [
        (typeof(ISchemaExpressionRoot), typeof(MigrationSchema), nameof(MigrationSchema.Table)),
        (typeof(ISchemaExpressionRoot), typeof(MigrationSchema), nameof(MigrationSchema.Schema)),
        (typeof(ISchemaExpressionRoot), typeof(MigrationSchema), nameof(MigrationSchema.Sequence)),
        (typeof(ISchemaSchemaSyntax), typeof(MigrationNamedSchema), nameof(MigrationNamedSchema.Exists)),
        (typeof(ISchemaSchemaSyntax), typeof(MigrationNamedSchema), nameof(MigrationNamedSchema.Table)),
        (typeof(ISchemaSchemaSyntax), typeof(MigrationNamedSchema), nameof(MigrationNamedSchema.Sequence)),
        (typeof(ISchemaTableSyntax), typeof(MigrationSchemaTable), nameof(MigrationSchemaTable.Exists)),
        (typeof(ISchemaTableSyntax), typeof(MigrationSchemaTable), nameof(MigrationSchemaTable.Column)),
        (typeof(ISchemaTableSyntax), typeof(MigrationSchemaTable), nameof(MigrationSchemaTable.Index)),
        (typeof(ISchemaTableSyntax), typeof(MigrationSchemaTable), nameof(MigrationSchemaTable.Constraint)),
        (typeof(ISchemaColumnSyntax), typeof(MigrationSchemaColumn), nameof(MigrationSchemaColumn.Exists)),
        (typeof(ISchemaIndexSyntax), typeof(MigrationSchemaIndex), nameof(MigrationSchemaIndex.Exists)),
        (typeof(ISchemaConstraintSyntax), typeof(MigrationSchemaConstraint), nameof(MigrationSchemaConstraint.Exists)),
        (typeof(ISchemaSequenceSyntax), typeof(MigrationSchemaSequence), nameof(MigrationSchemaSequence.Exists))
    ];

    [Fact]
    public void SchemaInspection_ReachableStages_AreMapped()
    {
        Assert.Empty(SchemaStageReachability.Unmapped(typeof(ISchemaExpressionRoot), TypeMapping));
    }

    [Fact]
    public void SchemaInspection_MissingReachableStage_IsDetected()
    {
        var incomplete = TypeMapping.Where(pair => pair.Key != typeof(ISchemaColumnSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        Assert.Contains(typeof(ISchemaColumnSyntax), SchemaStageReachability.Unmapped(typeof(ISchemaExpressionRoot), incomplete));
    }

    [Fact]
    public void SchemaInspection_PinnedMembers_HaveOwnedSignatures()
    {
        foreach (var (native, owned) in TypeMapping.Where(pair => pair.Key.IsInterface))
        {
            var nativeMethods = native.GetMethods();
            var ownedMethods = owned.GetMethods();

            Assert.Equal(nativeMethods.Length, ownedMethods.Length);
            foreach (var method in nativeMethods)
            {
                Assert.True(TypeMapping.TryGetValue(method.ReturnType, out var returnType));
                var parameterTypes = method.GetParameters().Select(parameter => TypeMapping[parameter.ParameterType]).ToArray();
                var equivalent = owned.GetMethod(method.Name, parameterTypes);

                Assert.NotNull(equivalent);
                Assert.Equal(returnType, equivalent.ReturnType);
            }
        }
    }

    [Fact]
    public void SchemaInspection_MemberInventory_CoversEveryNativeOverload()
    {
        var nativeMethods = TypeMapping.Keys.Where(type => type.IsInterface)
            .SelectMany(type => type.GetMethods().Select(method => (NativeTarget: type, Member: method.Name)))
            .ToArray();
        var recordedMethods = MemberInventory.Select(entry => (entry.NativeTarget, entry.Member)).ToArray();

        Assert.Equal(nativeMethods.Length, recordedMethods.Length);
        Assert.Equal(nativeMethods.ToHashSet(), recordedMethods.ToHashSet());
        foreach (var (nativeTarget, laravelStage, member) in MemberInventory)
        {
            Assert.Equal(TypeMapping[nativeTarget], laravelStage);
            Assert.Single(nativeTarget.GetMethods(), method => method.Name == member);
            Assert.Single(laravelStage.GetMethods(), method => method.Name == member);
        }
    }
}

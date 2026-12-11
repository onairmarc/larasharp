using FluentMigrator.Builders;
using FluentMigrator.Builders.Delete;
using FluentMigrator.Builders.Delete.Column;
using FluentMigrator.Builders.Delete.Constraint;
using FluentMigrator.Builders.Delete.DefaultConstraint;
using FluentMigrator.Builders.Delete.ForeignKey;
using FluentMigrator.Builders.Delete.Index;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class DeleteStageParityTests
{
    internal static readonly IReadOnlyDictionary<Type, Type> Mapping = new Dictionary<Type, Type>
        {
            [typeof(IDeleteExpressionRoot)] = typeof(MigrationDelete),
            [typeof(IIfExistsOrInSchemaSyntax)] = typeof(MigrationDeleteTable),
            [typeof(IInSchemaSyntax)] = typeof(MigrationDeleteInSchema),
            [typeof(IDeleteColumnFromTableSyntax)] = typeof(MigrationDeleteColumn),
            [typeof(IDeleteIndexForTableSyntax)] = typeof(MigrationDeleteIndex),
            [typeof(IDeleteIndexOnColumnOrInSchemaSyntax)] = typeof(MigrationDeleteIndexColumnsOrSchema),
            [typeof(IDeleteIndexOnColumnSyntax)] = typeof(MigrationDeleteIndexColumns),
            [typeof(IDeleteIndexOptionsSyntax)] = typeof(MigrationDeleteIndexOptions),
            [typeof(IDeleteConstraintOnTableSyntax)] = typeof(MigrationDeleteConstraint),
            [typeof(IDeleteConstraintInSchemaOptionsSyntax)] = typeof(MigrationDeleteConstraintOptions),
            [typeof(IDeleteConstraintColumnSyntax)] = typeof(MigrationDeleteConstraintColumns),
            [typeof(IDeleteDefaultConstraintOnTableSyntax)] = typeof(MigrationDeleteDefaultConstraint),
            [typeof(IDeleteDefaultConstraintOnColumnOrInSchemaSyntax)] = typeof(MigrationDeleteDefaultColumnOrSchema),
            [typeof(IDeleteDefaultConstraintOnColumnSyntax)] = typeof(MigrationDeleteDefaultColumn),
            [typeof(IDeleteForeignKeyOnTableSyntax)] = typeof(MigrationDeleteNamedForeignKey),
            [typeof(IDeleteForeignKeyFromTableSyntax)] = typeof(MigrationDeleteForeignKey),
            [typeof(IDeleteForeignKeyForeignColumnOrInSchemaSyntax)] = typeof(MigrationDeleteForeignColumnsOrSchema),
            [typeof(IDeleteForeignKeyForeignColumnSyntax)] = typeof(MigrationDeleteForeignColumns),
            [typeof(IDeleteForeignKeyToTableSyntax)] = typeof(MigrationDeleteForeignKeyToTable),
            [typeof(IDeleteForeignKeyPrimaryColumnSyntax)] = typeof(MigrationDeletePrimaryColumns),
            [typeof(string)] = typeof(string),
            [typeof(string[])] = typeof(string[]),
            [typeof(void)] = typeof(void)
        };

    internal static readonly (Type NativeTarget, Type LaravelStage, string Member, Type[] Parameters)[] MemberInventory =
        [
            (typeof(IIfExistsOrInSchemaSyntax), typeof(MigrationDeleteTable), nameof(MigrationDeleteTable.IfExists), []),
            (typeof(IInSchemaSyntax), typeof(MigrationDeleteInSchema), nameof(MigrationDeleteInSchema.InSchema), [typeof(string)]),
            (typeof(IDeleteColumnFromTableSyntax), typeof(MigrationDeleteColumn), nameof(MigrationDeleteColumn.Column), [typeof(string)]),
            (typeof(IDeleteColumnFromTableSyntax), typeof(MigrationDeleteColumn), nameof(MigrationDeleteColumn.FromTable), [typeof(string)]),
            (typeof(IDeleteIndexForTableSyntax), typeof(MigrationDeleteIndex), nameof(MigrationDeleteIndex.OnTable), [typeof(string)]),
            (typeof(IDeleteIndexForTableSyntax), typeof(MigrationDeleteIndex), nameof(MigrationDeleteIndex.WithOptions), []),
            (typeof(IDeleteIndexOnColumnOrInSchemaSyntax), typeof(MigrationDeleteIndexColumnsOrSchema),
                nameof(MigrationDeleteIndexColumnsOrSchema.InSchema), [typeof(string)]),
            (typeof(IDeleteIndexOnColumnSyntax), typeof(MigrationDeleteIndexColumns), nameof(MigrationDeleteIndexColumns.OnColumn), [typeof(string)]),
            (typeof(IDeleteIndexOnColumnSyntax), typeof(MigrationDeleteIndexColumns), nameof(MigrationDeleteIndexColumns.OnColumns), [typeof(string[])]),
            (typeof(IDeleteIndexOnColumnSyntax), typeof(MigrationDeleteIndexColumns), nameof(MigrationDeleteIndexColumns.WithOptions), []),
            (typeof(IDeleteConstraintOnTableSyntax), typeof(MigrationDeleteConstraint), nameof(MigrationDeleteConstraint.FromTable), [typeof(string)]),
            (typeof(IDeleteConstraintInSchemaOptionsSyntax), typeof(MigrationDeleteConstraintOptions), nameof(MigrationDeleteConstraintOptions.InSchema), [typeof(string)]),
            (typeof(IDeleteConstraintColumnSyntax), typeof(MigrationDeleteConstraintColumns), nameof(MigrationDeleteConstraintColumns.Column), [typeof(string)]),
            (typeof(IDeleteConstraintColumnSyntax), typeof(MigrationDeleteConstraintColumns), nameof(MigrationDeleteConstraintColumns.Columns), [typeof(string[])]),
            (typeof(IDeleteDefaultConstraintOnTableSyntax), typeof(MigrationDeleteDefaultConstraint), nameof(MigrationDeleteDefaultConstraint.OnTable), [typeof(string)]),
            (typeof(IDeleteDefaultConstraintOnColumnOrInSchemaSyntax), typeof(MigrationDeleteDefaultColumnOrSchema),
                nameof(MigrationDeleteDefaultColumnOrSchema.InSchema), [typeof(string)]),
            (typeof(IDeleteDefaultConstraintOnColumnSyntax), typeof(MigrationDeleteDefaultColumn), nameof(MigrationDeleteDefaultColumn.OnColumn), [typeof(string)]),
            (typeof(IDeleteForeignKeyOnTableSyntax), typeof(MigrationDeleteNamedForeignKey), nameof(MigrationDeleteNamedForeignKey.OnTable), [typeof(string)]),
            (typeof(IDeleteForeignKeyFromTableSyntax), typeof(MigrationDeleteForeignKey), nameof(MigrationDeleteForeignKey.FromTable), [typeof(string)]),
            (typeof(IDeleteForeignKeyForeignColumnOrInSchemaSyntax), typeof(MigrationDeleteForeignColumnsOrSchema),
                nameof(MigrationDeleteForeignColumnsOrSchema.InSchema), [typeof(string)]),
            (typeof(IDeleteForeignKeyForeignColumnSyntax), typeof(MigrationDeleteForeignColumns), nameof(MigrationDeleteForeignColumns.ForeignColumn), [typeof(string)]),
            (typeof(IDeleteForeignKeyForeignColumnSyntax), typeof(MigrationDeleteForeignColumns), nameof(MigrationDeleteForeignColumns.ForeignColumns), [typeof(string[])]),
            (typeof(IDeleteForeignKeyToTableSyntax), typeof(MigrationDeleteForeignKeyToTable), nameof(MigrationDeleteForeignKeyToTable.ToTable), [typeof(string)]),
            (typeof(IDeleteForeignKeyPrimaryColumnSyntax), typeof(MigrationDeletePrimaryColumns), nameof(MigrationDeletePrimaryColumns.PrimaryColumn), [typeof(string)]),
            (typeof(IDeleteForeignKeyPrimaryColumnSyntax), typeof(MigrationDeletePrimaryColumns), nameof(MigrationDeletePrimaryColumns.PrimaryColumns), [typeof(string[])])
        ];

    [Fact]
    public void DeleteSchemaStages_PinnedMembers_HaveOwnedSignatures()
    {
        var mapping = Mapping;
        var excluded = new HashSet<Type> { typeof(IDeleteDataOrInSchemaSyntax) };
        var inventory = MemberInventory;
        Assert.Distinct(inventory.Select(entry => entry.NativeTarget.GetMethod(entry.Member, entry.Parameters)));
        foreach (var (nativeTarget, laravelStage, member, parameters) in inventory)
        {
            Assert.Equal(mapping[nativeTarget], laravelStage);
            var nativeMethod = nativeTarget.GetMethod(member, parameters);
            var ownedMethod = laravelStage.GetMethod(member, parameters);
            Assert.NotNull(nativeMethod);
            Assert.NotNull(ownedMethod);
            Assert.Equal(mapping[nativeMethod.ReturnType], ownedMethod.ReturnType);
        }

        var additions = SchemaStageReachability.Reachable(typeof(IDeleteExpressionRoot))
            .Where(type => !mapping.ContainsKey(type)).ToHashSet();
        additions.UnionWith(excluded);
        Assert.Empty(SchemaStageReachability.Unmapped(typeof(IDeleteExpressionRoot), mapping, additions));
        var incomplete = mapping.Where(pair => pair.Key != typeof(IDeleteIndexOnColumnSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(IDeleteIndexOnColumnSyntax), SchemaStageReachability.Unmapped(typeof(IDeleteExpressionRoot), incomplete, excluded));

    }
}

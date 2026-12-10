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
        Assert.Equal(mapping.Keys.Where(type => type.IsInterface && type != typeof(IDeleteExpressionRoot)).Sum(type => type.GetMethods().Length), inventory.Length);
        Assert.Distinct(inventory.Select(entry => entry.NativeTarget.GetMethod(entry.Member, entry.Parameters)));
        foreach (var (nativeTarget, laravelStage, member, parameters) in inventory)
        {
            Assert.Equal(mapping[nativeTarget], laravelStage);
            Assert.NotNull(nativeTarget.GetMethod(member, parameters));
            Assert.NotNull(laravelStage.GetMethod(member, parameters));
        }

        Assert.Empty(SchemaStageReachability.Unmapped(typeof(IDeleteExpressionRoot), mapping, excluded));
        var incomplete = mapping.Where(pair => pair.Key != typeof(IDeleteIndexOnColumnSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(IDeleteIndexOnColumnSyntax), SchemaStageReachability.Unmapped(typeof(IDeleteExpressionRoot), incomplete, excluded));

        foreach (var (native, owned) in mapping.Where(pair => pair.Key.IsInterface && pair.Key != typeof(IDeleteExpressionRoot)))
        {
            var methods = native.GetMethods();
            Assert.Equal(methods.Length, owned.GetMethods().Length);
            foreach (var method in methods)
            {
                var parameters = method.GetParameters().Select(parameter => mapping[parameter.ParameterType]).ToArray();
                var equivalent = owned.GetMethod(method.Name, parameters);
                Assert.NotNull(equivalent);
                Assert.Equal(mapping[method.ReturnType], equivalent.ReturnType);
            }
        }
    }
}

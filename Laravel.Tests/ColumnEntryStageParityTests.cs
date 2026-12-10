using FluentMigrator.Builders;
using FluentMigrator.Builders.Alter.Column;
using FluentMigrator.Builders.Create.Column;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class ColumnEntryStageParityTests
{
    internal static readonly IReadOnlyDictionary<Type, Type> Mapping = new Dictionary<Type, Type>
        {
            [typeof(ICreateColumnOnTableSyntax)] = typeof(MigrationCreateColumnOnTable),
            [typeof(ICreateColumnAsTypeOrInSchemaSyntax)] = typeof(MigrationCreateColumnTypeOrSchema),
            [typeof(ICreateColumnAsTypeSyntax)] = typeof(MigrationColumnType<MigrationCreateColumnOptions>),
            [typeof(ICreateColumnOptionSyntax)] = typeof(MigrationCreateColumnOptions),
            [typeof(ICreateColumnOptionOrForeignKeyCascadeSyntax)] = typeof(MigrationCreateColumnCascade),
            [typeof(IAlterColumnOnTableSyntax)] = typeof(MigrationAlterColumnOnTable),
            [typeof(IAlterColumnAsTypeOrInSchemaSyntax)] = typeof(MigrationAlterColumnTypeOrSchema),
            [typeof(IAlterColumnAsTypeSyntax)] = typeof(MigrationColumnType<MigrationAlterColumnOptions>),
            [typeof(IAlterColumnOptionSyntax)] = typeof(MigrationAlterColumnOptions),
            [typeof(IAlterColumnOptionOrForeignKeyCascadeSyntax)] = typeof(MigrationAlterColumnCascade),
            [typeof(IColumnTypeSyntax<ICreateColumnOptionSyntax>)] = typeof(MigrationColumnType<MigrationCreateColumnOptions>),
            [typeof(IColumnOptionSyntax<ICreateColumnOptionSyntax, ICreateColumnOptionOrForeignKeyCascadeSyntax>)] =
                typeof(MigrationColumnOptions<MigrationCreateColumnOptions, MigrationCreateColumnCascade>),
            [typeof(IForeignKeyCascadeSyntax<ICreateColumnOptionSyntax, ICreateColumnOptionOrForeignKeyCascadeSyntax>)] =
                typeof(MigrationColumnCascade<MigrationCreateColumnOptions, MigrationCreateColumnCascade>),
            [typeof(IColumnTypeSyntax<IAlterColumnOptionSyntax>)] = typeof(MigrationColumnType<MigrationAlterColumnOptions>),
            [typeof(IColumnOptionSyntax<IAlterColumnOptionSyntax, IAlterColumnOptionOrForeignKeyCascadeSyntax>)] =
                typeof(MigrationColumnOptions<MigrationAlterColumnOptions, MigrationAlterColumnCascade>),
            [typeof(IForeignKeyCascadeSyntax<IAlterColumnOptionSyntax, IAlterColumnOptionOrForeignKeyCascadeSyntax>)] =
                typeof(MigrationColumnCascade<MigrationAlterColumnOptions, MigrationAlterColumnCascade>),
            [typeof(string)] = typeof(string),
            [typeof(object)] = typeof(object)
        };

    internal static readonly (Type NativeTarget, Type LaravelStage, string Member, Type[] Parameters)[] MemberInventory =
        [
            (typeof(ICreateColumnOnTableSyntax), typeof(MigrationCreateColumnOnTable), nameof(MigrationCreateColumnOnTable.OnTable), [typeof(string)]),
            (typeof(ICreateColumnAsTypeOrInSchemaSyntax), typeof(MigrationCreateColumnTypeOrSchema),
                nameof(MigrationCreateColumnTypeOrSchema.InSchema), [typeof(string)]),
            (typeof(ICreateColumnOptionSyntax), typeof(MigrationCreateColumnOptions), nameof(MigrationCreateColumnOptions.SetExistingRowsTo), [typeof(object)]),
            (typeof(IAlterColumnOnTableSyntax), typeof(MigrationAlterColumnOnTable), nameof(MigrationAlterColumnOnTable.OnTable), [typeof(string)]),
            (typeof(IAlterColumnAsTypeOrInSchemaSyntax), typeof(MigrationAlterColumnTypeOrSchema),
                nameof(MigrationAlterColumnTypeOrSchema.InSchema), [typeof(string)])
        ];

    [Fact]
    public void ColumnEntryStages_PinnedMembers_HaveOwnedSignatures()
    {
        var mapping = Mapping;
        var inventory = MemberInventory;
        var entryStages = new[]
        {
            typeof(ICreateColumnOnTableSyntax),
            typeof(ICreateColumnAsTypeOrInSchemaSyntax),
            typeof(ICreateColumnOptionSyntax),
            typeof(ICreateColumnOptionOrForeignKeyCascadeSyntax),
            typeof(IAlterColumnOnTableSyntax),
            typeof(IAlterColumnAsTypeOrInSchemaSyntax),
            typeof(IAlterColumnOptionSyntax),
            typeof(IAlterColumnOptionOrForeignKeyCascadeSyntax)
        };
        Assert.Equal(entryStages.Sum(type => type.GetMethods().Length), inventory.Length);
        Assert.Distinct(inventory.Select(entry => entry.NativeTarget.GetMethod(entry.Member, entry.Parameters)));
        foreach (var (nativeTarget, laravelStage, member, parameters) in inventory)
        {
            Assert.Equal(mapping[nativeTarget], laravelStage);
            Assert.NotNull(nativeTarget.GetMethod(member, parameters));
            Assert.NotNull(laravelStage.GetMethod(member, parameters));
        }

        Assert.Empty(SchemaStageReachability.Unmapped(typeof(ICreateColumnOnTableSyntax), mapping));
        Assert.Empty(SchemaStageReachability.Unmapped(typeof(IAlterColumnOnTableSyntax), mapping));
        var incomplete = mapping.Where(pair => pair.Key != typeof(IAlterColumnOptionSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(IAlterColumnOptionSyntax), SchemaStageReachability.Unmapped(typeof(IAlterColumnOnTableSyntax), incomplete));

        foreach (var native in entryStages)
        {
            var owned = mapping[native];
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

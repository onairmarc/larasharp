using FluentMigrator.Builders;
using FluentMigrator.Builders.Alter.Table;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class AlterTableStageParityTests
{
    internal static readonly IReadOnlyDictionary<Type, Type> Mapping = new Dictionary<Type, Type>
        {
            [typeof(IAlterTableAddColumnOrAlterColumnOrSchemaOrDescriptionSyntax)] = typeof(MigrationAlterTableStart),
            [typeof(IAlterTableAddColumnOrAlterColumnOrSchemaSyntax)] = typeof(MigrationAlterTableSchema),
            [typeof(IAlterTableAddColumnOrAlterColumnSyntax)] = typeof(MigrationAlterTable),
            [typeof(IAlterTableColumnAsTypeSyntax)] = typeof(MigrationColumnType<MigrationAlterTableColumnOptions>),
            [typeof(IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax)] = typeof(MigrationAlterTableColumnOptions),
            [typeof(IAlterTableColumnOptionOrAddColumnOrAlterColumnOrForeignKeyCascadeSyntax)] = typeof(MigrationAlterTableColumnCascade),
            [typeof(IColumnTypeSyntax<IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax>)] = typeof(MigrationColumnType<MigrationAlterTableColumnOptions>),
            [typeof(IColumnOptionSyntax<IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax,
                IAlterTableColumnOptionOrAddColumnOrAlterColumnOrForeignKeyCascadeSyntax>)] =
                typeof(MigrationColumnOptions<MigrationAlterTableColumnOptions, MigrationAlterTableColumnCascade>),
            [typeof(IForeignKeyCascadeSyntax<IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax,
                IAlterTableColumnOptionOrAddColumnOrAlterColumnOrForeignKeyCascadeSyntax>)] =
                typeof(MigrationColumnCascade<MigrationAlterTableColumnOptions, MigrationAlterTableColumnCascade>),
            [typeof(string)] = typeof(string),
            [typeof(object)] = typeof(object),
            [typeof(void)] = typeof(void)
        };

    internal static readonly (Type NativeTarget, Type LaravelStage, string Member, Type[] Parameters)[] MemberInventory =
        [
            (typeof(IAlterTableAddColumnOrAlterColumnOrSchemaOrDescriptionSyntax), typeof(MigrationAlterTableStart),
                nameof(MigrationAlterTableStart.WithDescription), [typeof(string)]),
            (typeof(IAlterTableAddColumnOrAlterColumnOrSchemaSyntax), typeof(MigrationAlterTableSchema),
                nameof(MigrationAlterTableSchema.InSchema), [typeof(string)]),
            (typeof(IAlterTableAddColumnOrAlterColumnSyntax), typeof(MigrationAlterTable), nameof(MigrationAlterTable.AddColumn), [typeof(string)]),
            (typeof(IAlterTableAddColumnOrAlterColumnSyntax), typeof(MigrationAlterTable), nameof(MigrationAlterTable.AlterColumn), [typeof(string)]),
            (typeof(IAlterTableAddColumnOrAlterColumnSyntax), typeof(MigrationAlterTable), nameof(MigrationAlterTable.ToSchema), [typeof(string)]),
            (typeof(IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax), typeof(MigrationAlterTableColumnOptions),
                nameof(MigrationAlterTableColumnOptions.SetExistingRowsTo), [typeof(object)])
        ];

    [Fact]
    public void AlterTableStages_PinnedMembers_HaveOwnedSignatures()
    {
        var mapping = Mapping;
        var inventory = MemberInventory;
        var entryStages = new[]
        {
            typeof(IAlterTableAddColumnOrAlterColumnOrSchemaOrDescriptionSyntax),
            typeof(IAlterTableAddColumnOrAlterColumnOrSchemaSyntax),
            typeof(IAlterTableAddColumnOrAlterColumnSyntax),
            typeof(IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax),
            typeof(IAlterTableColumnOptionOrAddColumnOrAlterColumnOrForeignKeyCascadeSyntax)
        };
        Assert.Equal(entryStages.Sum(type => type.GetMethods().Length), inventory.Length);
        Assert.Distinct(inventory.Select(entry => entry.NativeTarget.GetMethod(entry.Member, entry.Parameters)));
        foreach (var (nativeTarget, laravelStage, member, parameters) in inventory)
        {
            Assert.Equal(mapping[nativeTarget], laravelStage);
            Assert.NotNull(nativeTarget.GetMethod(member, parameters));
            Assert.NotNull(laravelStage.GetMethod(member, parameters));
        }

        Assert.Empty(SchemaStageReachability.Unmapped(typeof(IAlterTableAddColumnOrAlterColumnOrSchemaOrDescriptionSyntax), mapping));
        var incomplete = mapping.Where(pair => pair.Key != typeof(IAlterTableColumnAsTypeSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(IAlterTableColumnAsTypeSyntax),
            SchemaStageReachability.Unmapped(typeof(IAlterTableAddColumnOrAlterColumnOrSchemaOrDescriptionSyntax), incomplete));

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

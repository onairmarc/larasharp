using FluentMigrator.Builders;
using FluentMigrator.Builders.Create.Table;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class CreateTableStageParityTests
{
    internal static readonly IReadOnlyDictionary<Type, Type> Mapping = new Dictionary<Type, Type>
        {
            [typeof(ICreateTableWithColumnOrSchemaOrDescriptionSyntax)] = typeof(MigrationCreateTableStart),
            [typeof(ICreateTableWithColumnOrSchemaSyntax)] = typeof(MigrationCreateTableSchema),
            [typeof(ICreateTableWithColumnSyntax)] = typeof(MigrationCreateTableColumns),
            [typeof(ICreateTableColumnAsTypeSyntax)] = typeof(MigrationCreateTableColumnType),
            [typeof(ICreateTableColumnOptionOrWithColumnSyntax)] = typeof(MigrationCreateTableColumnOptions),
            [typeof(ICreateTableColumnOptionOrForeignKeyCascadeOrWithColumnSyntax)] = typeof(MigrationCreateTableColumnCascade),
            [typeof(IColumnTypeSyntax<ICreateTableColumnOptionOrWithColumnSyntax>)] = typeof(MigrationCreateTableColumnType),
            [typeof(IColumnOptionSyntax<ICreateTableColumnOptionOrWithColumnSyntax,
                ICreateTableColumnOptionOrForeignKeyCascadeOrWithColumnSyntax>)] = typeof(MigrationCreateTableColumnOptions),
            [typeof(IForeignKeyCascadeSyntax<ICreateTableColumnOptionOrWithColumnSyntax,
                ICreateTableColumnOptionOrForeignKeyCascadeOrWithColumnSyntax>)] = typeof(MigrationCreateTableColumnCascade),
            [typeof(string)] = typeof(string)
        };

    internal static readonly (Type NativeTarget, Type LaravelStage, string Member, Type[] Parameters)[] MemberInventory =
        [
            (typeof(ICreateTableWithColumnOrSchemaOrDescriptionSyntax), typeof(MigrationCreateTableStart),
                nameof(MigrationCreateTableStart.WithDescription), [typeof(string)]),
            (typeof(ICreateTableWithColumnOrSchemaSyntax), typeof(MigrationCreateTableSchema), nameof(MigrationCreateTableSchema.InSchema), [typeof(string)]),
            (typeof(ICreateTableWithColumnSyntax), typeof(MigrationCreateTableColumns), nameof(MigrationCreateTableColumns.WithColumn), [typeof(string)])
        ];

    [Fact]
    public void CreateTableEntryStages_PinnedMembers_HaveOwnedSignatures()
    {
        var mapping = Mapping;
        var inventory = MemberInventory;
        var entryStages = new[]
        {
            typeof(ICreateTableWithColumnOrSchemaOrDescriptionSyntax),
            typeof(ICreateTableWithColumnOrSchemaSyntax),
            typeof(ICreateTableWithColumnSyntax)
        };
        Assert.Equal(entryStages.Sum(type => type.GetMethods().Length), inventory.Length);
        Assert.Distinct(inventory.Select(entry => entry.NativeTarget.GetMethod(entry.Member, entry.Parameters)));
        foreach (var (nativeTarget, laravelStage, member, parameters) in inventory)
        {
            Assert.Equal(mapping[nativeTarget], laravelStage);
            Assert.NotNull(nativeTarget.GetMethod(member, parameters));
            Assert.NotNull(laravelStage.GetMethod(member, parameters));
        }

        Assert.Empty(SchemaStageReachability.Unmapped(typeof(ICreateTableWithColumnOrSchemaOrDescriptionSyntax), mapping));
        var incomplete = mapping.Where(pair => pair.Key != typeof(ICreateTableColumnAsTypeSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(ICreateTableColumnAsTypeSyntax),
            SchemaStageReachability.Unmapped(typeof(ICreateTableWithColumnOrSchemaOrDescriptionSyntax), incomplete));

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

using System.Data;
using FluentMigrator.Builders.Create.ForeignKey;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class CreateForeignKeyParityTests
{
    internal static readonly IReadOnlyDictionary<Type, Type> Mapping = new Dictionary<Type, Type>
        {
            [typeof(ICreateForeignKeyFromTableSyntax)] = typeof(MigrationCreateForeignKey),
            [typeof(ICreateForeignKeyForeignColumnOrInSchemaSyntax)] = typeof(MigrationCreateForeignColumnsOrSchema),
            [typeof(ICreateForeignKeyForeignColumnSyntax)] = typeof(MigrationCreateForeignColumns),
            [typeof(ICreateForeignKeyToTableSyntax)] = typeof(MigrationCreateForeignKeyToTable),
            [typeof(ICreateForeignKeyPrimaryColumnOrInSchemaSyntax)] = typeof(MigrationCreatePrimaryColumnsOrSchema),
            [typeof(ICreateForeignKeyPrimaryColumnSyntax)] = typeof(MigrationCreatePrimaryColumns),
            [typeof(ICreateForeignKeyCascadeSyntax)] = typeof(MigrationCreateForeignKeyCascade),
            [typeof(string)] = typeof(string),
            [typeof(string[])] = typeof(string[]),
            [typeof(Rule)] = typeof(Rule),
            [typeof(void)] = typeof(void)
        };

    internal static readonly (Type NativeTarget, Type LaravelStage, string Member, Type[] Parameters)[] MemberInventory =
        [
            (typeof(ICreateForeignKeyFromTableSyntax), typeof(MigrationCreateForeignKey), nameof(MigrationCreateForeignKey.FromTable), [typeof(string)]),
            (typeof(ICreateForeignKeyForeignColumnOrInSchemaSyntax), typeof(MigrationCreateForeignColumnsOrSchema),
                nameof(MigrationCreateForeignColumnsOrSchema.InSchema), [typeof(string)]),
            (typeof(ICreateForeignKeyForeignColumnSyntax), typeof(MigrationCreateForeignColumns), nameof(MigrationCreateForeignColumns.ForeignColumn), [typeof(string)]),
            (typeof(ICreateForeignKeyForeignColumnSyntax), typeof(MigrationCreateForeignColumns), nameof(MigrationCreateForeignColumns.ForeignColumns), [typeof(string[])]),
            (typeof(ICreateForeignKeyToTableSyntax), typeof(MigrationCreateForeignKeyToTable), nameof(MigrationCreateForeignKeyToTable.ToTable), [typeof(string)]),
            (typeof(ICreateForeignKeyPrimaryColumnOrInSchemaSyntax), typeof(MigrationCreatePrimaryColumnsOrSchema),
                nameof(MigrationCreatePrimaryColumnsOrSchema.InSchema), [typeof(string)]),
            (typeof(ICreateForeignKeyPrimaryColumnSyntax), typeof(MigrationCreatePrimaryColumns), nameof(MigrationCreatePrimaryColumns.PrimaryColumn), [typeof(string)]),
            (typeof(ICreateForeignKeyPrimaryColumnSyntax), typeof(MigrationCreatePrimaryColumns), nameof(MigrationCreatePrimaryColumns.PrimaryColumns), [typeof(string[])]),
            (typeof(ICreateForeignKeyCascadeSyntax), typeof(MigrationCreateForeignKeyCascade), nameof(MigrationCreateForeignKeyCascade.OnDelete), [typeof(Rule)]),
            (typeof(ICreateForeignKeyCascadeSyntax), typeof(MigrationCreateForeignKeyCascade), nameof(MigrationCreateForeignKeyCascade.OnUpdate), [typeof(Rule)]),
            (typeof(ICreateForeignKeyCascadeSyntax), typeof(MigrationCreateForeignKeyCascade), nameof(MigrationCreateForeignKeyCascade.OnDeleteOrUpdate), [typeof(Rule)])
        ];

    [Fact]
    public void ForeignKeyStages_PinnedMembers_HaveOwnedSignatures()
    {
        var typeMapping = Mapping;
        var inventory = MemberInventory;
        Assert.Equal(typeMapping.Keys.Where(type => type.IsInterface).Sum(type => type.GetMethods().Length), inventory.Length);
        Assert.Distinct(inventory.Select(entry => entry.NativeTarget.GetMethod(entry.Member, entry.Parameters)));
        foreach (var (nativeTarget, laravelStage, member, parameters) in inventory)
        {
            Assert.Equal(typeMapping[nativeTarget], laravelStage);
            Assert.NotNull(nativeTarget.GetMethod(member, parameters));
            Assert.NotNull(laravelStage.GetMethod(member, parameters));
        }

        Assert.Empty(SchemaStageReachability.Unmapped(typeof(ICreateForeignKeyFromTableSyntax), typeMapping));
        var incomplete = typeMapping.Where(pair => pair.Key != typeof(ICreateForeignKeyPrimaryColumnSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(ICreateForeignKeyPrimaryColumnSyntax),
            SchemaStageReachability.Unmapped(typeof(ICreateForeignKeyFromTableSyntax), incomplete));

        foreach (var (native, owned) in typeMapping.Where(pair => pair.Key.IsInterface))
        {
            var nativeMethods = native.GetMethods();
            var ownedMethods = owned.GetMethods();

            Assert.Equal(nativeMethods.Length, ownedMethods.Length);
            foreach (var method in nativeMethods)
            {
                Assert.True(typeMapping.TryGetValue(method.ReturnType, out var returnType));
                var parameterTypes = method.GetParameters().Select(parameter => typeMapping[parameter.ParameterType]).ToArray();
                var equivalent = owned.GetMethod(method.Name, parameterTypes);

                Assert.NotNull(equivalent);
                Assert.Equal(returnType, equivalent.ReturnType);
            }
        }
    }
}

using FluentMigrator.Builders.Create.Constraint;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class CreateConstraintParityTests
{
    internal static readonly IReadOnlyDictionary<Type, Type> Mapping = new Dictionary<Type, Type>
        {
            [typeof(ICreateConstraintOnTableSyntax)] = typeof(MigrationCreateConstraint),
            [typeof(ICreateConstraintWithSchemaOrColumnSyntax)] = typeof(MigrationCreateConstraintColumnsOrSchema),
            [typeof(ICreateConstraintWithSchemaSyntax)] = typeof(MigrationCreateConstraintSchema),
            [typeof(ICreateConstraintColumnsSyntax)] = typeof(MigrationCreateConstraintColumns),
            [typeof(ICreateConstraintOptionsSyntax)] = typeof(MigrationCreateConstraintOptions),
            [typeof(string)] = typeof(string),
            [typeof(string[])] = typeof(string[])
        };

    internal static readonly (Type NativeTarget, Type LaravelStage, string Member, Type[] Parameters)[] MemberInventory =
        [
            (typeof(ICreateConstraintOnTableSyntax), typeof(MigrationCreateConstraint), nameof(MigrationCreateConstraint.OnTable), [typeof(string)]),
            (typeof(ICreateConstraintWithSchemaSyntax), typeof(MigrationCreateConstraintSchema), nameof(MigrationCreateConstraintSchema.WithSchema), [typeof(string)]),
            (typeof(ICreateConstraintColumnsSyntax), typeof(MigrationCreateConstraintColumns), nameof(MigrationCreateConstraintColumns.Column), [typeof(string)]),
            (typeof(ICreateConstraintColumnsSyntax), typeof(MigrationCreateConstraintColumns), nameof(MigrationCreateConstraintColumns.Columns), [typeof(string[])])
        ];

    [Fact]
    public void ConstraintStages_PinnedMembers_HaveOwnedSignatures()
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

        Assert.Empty(SchemaStageReachability.Unmapped(typeof(ICreateConstraintOnTableSyntax), mapping));
        var incomplete = mapping.Where(pair => pair.Key != typeof(ICreateConstraintColumnsSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(ICreateConstraintColumnsSyntax), SchemaStageReachability.Unmapped(typeof(ICreateConstraintOnTableSyntax), incomplete));

        foreach (var (native, owned) in mapping.Where(pair => pair.Key.IsInterface))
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

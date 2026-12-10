using FluentMigrator.Builders.Create;
using FluentMigrator.Builders.Create.Column;
using FluentMigrator.Builders.Create.Constraint;
using FluentMigrator.Builders.Create.ForeignKey;
using FluentMigrator.Builders.Create.Index;
using FluentMigrator.Builders.Create.Schema;
using FluentMigrator.Builders.Create.Sequence;
using FluentMigrator.Builders.Create.Table;
using Laravel.Database;
using Xunit;

namespace Laravel.Tests;

public class CreateRootParityTests
{
    internal static readonly (string Member, Type[] Parameters)[] MemberInventory =
    [
        (nameof(MigrationCreate.Schema), [typeof(string)]),
        (nameof(MigrationCreate.Table), [typeof(string)]),
        (nameof(MigrationCreate.Column), [typeof(string)]),
        (nameof(MigrationCreate.ForeignKey), []),
        (nameof(MigrationCreate.ForeignKey), [typeof(string)]),
        (nameof(MigrationCreate.Index), []),
        (nameof(MigrationCreate.Index), [typeof(string)]),
        (nameof(MigrationCreate.PrimaryKey), []),
        (nameof(MigrationCreate.PrimaryKey), [typeof(string)]),
        (nameof(MigrationCreate.UniqueConstraint), []),
        (nameof(MigrationCreate.UniqueConstraint), [typeof(string)]),
        (nameof(MigrationCreate.Sequence), [typeof(string)])
    ];

    [Fact]
    public void CreateRoot_PinnedMembers_HaveOwnedSignatures()
    {
        var returnTypes = new Dictionary<Type, Type>
        {
            [typeof(ICreateSchemaOptionsSyntax)] = typeof(MigrationCreateSchemaOptions),
            [typeof(ICreateTableWithColumnOrSchemaOrDescriptionSyntax)] = typeof(MigrationCreateTableStart),
            [typeof(ICreateColumnOnTableSyntax)] = typeof(MigrationCreateColumnOnTable),
            [typeof(ICreateForeignKeyFromTableSyntax)] = typeof(MigrationCreateForeignKey),
            [typeof(ICreateIndexForTableSyntax)] = typeof(MigrationCreateIndexForTable),
            [typeof(ICreateSequenceInSchemaSyntax)] = typeof(MigrationCreateSequenceInSchema),
            [typeof(ICreateConstraintOnTableSyntax)] = typeof(MigrationCreateConstraint)
        };
        var nativeMethods = typeof(ICreateExpressionRoot).GetMethods();
        var inventory = MemberInventory;
        Assert.Equal(nativeMethods.Length, inventory.Length);
        Assert.Distinct(inventory.Select(entry => typeof(ICreateExpressionRoot).GetMethod(entry.Member, entry.Parameters)));
        foreach (var (member, parameters) in inventory)
        {
            Assert.NotNull(typeof(ICreateExpressionRoot).GetMethod(member, parameters));
            Assert.NotNull(typeof(MigrationCreate).GetMethod(member, parameters));
        }
        Assert.Equal(nativeMethods.Length, typeof(MigrationCreate).GetMethods().Length);

        foreach (var method in nativeMethods)
        {
            var parameters = method.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
            var owned = typeof(MigrationCreate).GetMethod(method.Name, parameters);

            Assert.NotNull(owned);
            Assert.True(returnTypes.TryGetValue(method.ReturnType, out var returnType));
            Assert.Equal(returnType, owned.ReturnType);
        }
    }
}

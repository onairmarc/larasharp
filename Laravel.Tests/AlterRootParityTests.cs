using FluentMigrator.Builders.Alter;
using FluentMigrator.Builders.Alter.Column;
using FluentMigrator.Builders.Alter.Table;
using Laravel.Database;
using Xunit;

namespace Laravel.Tests;

public class AlterRootParityTests
{
    internal static readonly string[] MemberInventory = [nameof(MigrationAlter.Table), nameof(MigrationAlter.Column)];

    [Fact]
    public void AlterRoot_PinnedMembers_HaveOwnedSignatures()
    {
        var returnTypes = new Dictionary<Type, Type>
        {
            [typeof(IAlterTableAddColumnOrAlterColumnOrSchemaOrDescriptionSyntax)] = typeof(MigrationAlterTableStart),
            [typeof(IAlterColumnOnTableSyntax)] = typeof(MigrationAlterColumnOnTable)
        };
        var nativeMethods = typeof(IAlterExpressionRoot).GetMethods();
        var inventory = MemberInventory;
        Assert.Equal(nativeMethods.Length, inventory.Length);
        Assert.Distinct(inventory);
        foreach (var member in inventory)
        {
            Assert.NotNull(typeof(IAlterExpressionRoot).GetMethod(member, [typeof(string)]));
            Assert.NotNull(typeof(MigrationAlter).GetMethod(member, [typeof(string)]));
        }
        Assert.Equal(nativeMethods.Length, typeof(MigrationAlter).GetMethods().Length);

        foreach (var method in nativeMethods)
        {
            var parameters = method.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
            var owned = typeof(MigrationAlter).GetMethod(method.Name, parameters);

            Assert.NotNull(owned);
            Assert.True(returnTypes.TryGetValue(method.ReturnType, out var returnType));
            Assert.Equal(returnType, owned.ReturnType);
        }
    }
}

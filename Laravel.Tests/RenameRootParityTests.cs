using FluentMigrator.Builders.Rename;
using FluentMigrator.Builders.Rename.Column;
using FluentMigrator.Builders.Rename.Table;
using Laravel.Database;
using Xunit;

namespace Laravel.Tests;

public class RenameRootParityTests
{
    [Fact]
    public void RenameRoot_PinnedMembers_HaveOwnedSignatures()
    {
        var returnTypes = new Dictionary<Type, Type>
        {
            [typeof(IRenameTableToOrInSchemaSyntax)] = typeof(RenameTableToOrInSchema),
            [typeof(IRenameColumnTableSyntax)] = typeof(RenameColumnTable)
        };
        var nativeMethods = typeof(IRenameExpressionRoot).GetMethods();
        Assert.Equal(nativeMethods.Length, typeof(MigrationRename).GetMethods().Length);

        foreach (var method in nativeMethods)
        {
            var parameterTypes = method.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
            var equivalent = typeof(MigrationRename).GetMethod(method.Name, parameterTypes);

            Assert.NotNull(equivalent);
            Assert.True(returnTypes.TryGetValue(method.ReturnType, out var returnType));
            Assert.Equal(returnType, equivalent.ReturnType);
        }
    }
}

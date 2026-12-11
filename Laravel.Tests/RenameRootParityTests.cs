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
        foreach (var name in new[] { nameof(MigrationRename.Table), nameof(MigrationRename.Column) })
        {
            var method = typeof(IRenameExpressionRoot).GetMethod(name, [typeof(string)]);
            Assert.NotNull(method);
            var parameterTypes = method.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
            var equivalent = typeof(MigrationRename).GetMethod(method.Name, parameterTypes);

            Assert.NotNull(equivalent);
            Assert.True(returnTypes.TryGetValue(method.ReturnType, out var returnType));
            Assert.Equal(returnType, equivalent.ReturnType);
        }
    }
}

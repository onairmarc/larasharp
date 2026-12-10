using FluentMigrator.Builders;
using FluentMigrator.Builders.Create.Table;
using FluentMigrator.Model;
using Laravel.Database;
using Xunit;

namespace Laravel.Tests;

public class CreateTableColumnTypeParityTests
{
    [Fact]
    public void ColumnTypes_BuiltInOverloads_HaveOwnedSignatures()
    {
        var native = typeof(IColumnTypeSyntax<ICreateTableColumnOptionOrWithColumnSyntax>);
        var owned = typeof(MigrationCreateTableColumnType);
        var nativeMethods = native.GetMethods();

        Assert.Equal(nativeMethods.Length, owned.GetMethods().Length);
        foreach (var method in nativeMethods)
        {
            var parameters = method.GetParameters()
                .Select(parameter => parameter.ParameterType == typeof(IColumnDataType) ? typeof(MigrationColumnDataType) : parameter.ParameterType)
                .ToArray();
            var equivalent = owned.GetMethod(method.Name, parameters);
            Assert.NotNull(equivalent);
            Assert.Equal(typeof(MigrationCreateTableColumnOptions), equivalent.ReturnType);
        }
    }
}

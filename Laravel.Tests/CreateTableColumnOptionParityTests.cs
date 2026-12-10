using FluentMigrator;
using FluentMigrator.Builders;
using FluentMigrator.Builders.Create.Table;
using Laravel.Database;
using Xunit;

namespace Laravel.Tests;

public class CreateTableColumnOptionParityTests
{
    [Fact]
    public void ColumnOptions_PinnedOverloads_HaveOwnedSignatures()
    {
        var mapping = new Dictionary<Type, Type>
        {
            [typeof(ICreateTableColumnOptionOrWithColumnSyntax)] = typeof(MigrationCreateTableColumnOptions),
            [typeof(ICreateTableColumnOptionOrForeignKeyCascadeOrWithColumnSyntax)] = typeof(MigrationCreateTableColumnCascade),
            [typeof(SystemMethods)] = typeof(MigrationSystemMethod)
        };
        var native = typeof(IColumnOptionSyntax<ICreateTableColumnOptionOrWithColumnSyntax,
            ICreateTableColumnOptionOrForeignKeyCascadeOrWithColumnSyntax>);
        var owned = typeof(MigrationCreateTableColumnOptions);

        Assert.Equal(native.GetMethods().Length, owned.GetMethods().Length);
        foreach (var method in native.GetMethods())
        {
            var parameters = method.GetParameters()
                .Select(parameter => mapping.GetValueOrDefault(parameter.ParameterType, parameter.ParameterType))
                .ToArray();
            var equivalent = owned.GetMethod(method.Name, parameters);
            Assert.NotNull(equivalent);
            Assert.Equal(mapping[method.ReturnType], equivalent.ReturnType);
        }
    }

    [Fact]
    public void SystemMethods_PinnedValues_MatchOwnedEnum()
    {
        Assert.Equal(Enum.GetNames<SystemMethods>(), Enum.GetNames<MigrationSystemMethod>());
        Assert.Equal(Enum.GetValues<SystemMethods>().Select(value => (int)value),
            Enum.GetValues<MigrationSystemMethod>().Select(value => (int)value));
    }
}

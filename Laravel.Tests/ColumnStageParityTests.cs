using FluentMigrator.Builders;
using FluentMigrator.Builders.Create.Column;
using FluentMigrator.Model;
using Laravel.Database;
using Xunit;

namespace Laravel.Tests;

public class ColumnStageParityTests
{
    internal static readonly (string Member, Type[] Parameters)[] TypeInventory =
        [
            ("AsColumnDataType", [typeof(IColumnDataType)]),
            ("AsAnsiString", []), ("AsAnsiString", [typeof(string)]), ("AsAnsiString", [typeof(int)]),
            ("AsAnsiString", [typeof(int), typeof(string)]),
            ("AsBinary", []), ("AsBinary", [typeof(int)]),
            ("AsByte", []), ("AsCurrency", []), ("AsDate", []), ("AsDateTime", []), ("AsDateTime2", []),
            ("AsDateTimeOffset", []), ("AsDateTimeOffset", [typeof(int)]),
            ("AsDecimal", []), ("AsDecimal", [typeof(int), typeof(int)]),
            ("AsDouble", []), ("AsGuid", []),
            ("AsFixedLengthString", [typeof(int)]), ("AsFixedLengthString", [typeof(int), typeof(string)]),
            ("AsFixedLengthAnsiString", [typeof(int)]), ("AsFixedLengthAnsiString", [typeof(int), typeof(string)]),
            ("AsFloat", []), ("AsInt16", []), ("AsInt64", []), ("AsInt32", []),
            ("AsString", []), ("AsString", [typeof(int)]), ("AsString", [typeof(string)]),
            ("AsString", [typeof(int), typeof(string)]), ("AsBoolean", []),
            ("AsTime", []), ("AsXml", []), ("AsXml", [typeof(int)]), ("AsCustom", [typeof(string)])
        ];

    [Fact]
    public void ColumnType_PinnedMembers_HaveOwnedSignatures()
    {
        var native = typeof(IColumnTypeSyntax<ICreateColumnOptionSyntax>);
        var methods = native.GetMethods();
        var inventory = TypeInventory;
        Assert.Equal(methods.Length, inventory.Length);
        Assert.Distinct(inventory.Select(entry => native.GetMethod(entry.Member, entry.Parameters)));
        foreach (var (member, parameters) in inventory)
            Assert.NotNull(native.GetMethod(member, parameters));
        Assert.Equal(methods.Length, typeof(MigrationColumnType<MigrationCreateColumnOptions>).GetMethods().Length);

        foreach (var method in methods)
        {
            var parameters = method.GetParameters()
                .Select(parameter => parameter.ParameterType == typeof(IColumnDataType) ? typeof(MigrationColumnDataType) : parameter.ParameterType)
                .ToArray();
            var owned = typeof(MigrationColumnType<MigrationCreateColumnOptions>).GetMethod(method.Name, parameters);
            Assert.NotNull(owned);
            Assert.Equal(typeof(MigrationCreateColumnOptions), owned.ReturnType);
        }
    }

    internal static readonly (string Member, Type[] Parameters)[] OptionInventory =
        [
            ("Nullable", []), ("NotNullable", []), ("WithDefaultValue", [typeof(object)]),
            ("WithDefault", [typeof(FluentMigrator.SystemMethods)]), ("WithColumnDescription", [typeof(string)]),
            ("WithColumnAdditionalDescription", [typeof(string), typeof(string)]),
            ("WithColumnAdditionalDescriptions", [typeof(Dictionary<string, string>)]),
            ("Identity", []), ("Indexed", []), ("Indexed", [typeof(string)]),
            ("PrimaryKey", []), ("PrimaryKey", [typeof(string)]), ("Computed", [typeof(string), typeof(bool)]),
            ("Unique", []), ("Unique", [typeof(string)]), ("ForeignKey", []),
            ("ForeignKey", [typeof(string), typeof(string)]), ("ForeignKey", [typeof(string), typeof(string), typeof(string)]),
            ("ForeignKey", [typeof(string), typeof(string), typeof(string), typeof(string)]),
            ("ReferencedBy", [typeof(string), typeof(string)]), ("ReferencedBy", [typeof(string), typeof(string), typeof(string)]),
            ("ReferencedBy", [typeof(string), typeof(string), typeof(string), typeof(string)])
        ];

    [Fact]
    public void ColumnOptions_PinnedMembers_HaveOwnedSignatures()
    {
        var native = typeof(IColumnOptionSyntax<ICreateColumnOptionSyntax, ICreateColumnOptionOrForeignKeyCascadeSyntax>);
        var methods = native.GetMethods();
        var inventory = OptionInventory;
        Assert.Equal(methods.Length, inventory.Length);
        Assert.Distinct(inventory.Select(entry => native.GetMethod(entry.Member, entry.Parameters)));
        foreach (var (member, parameters) in inventory)
            Assert.NotNull(native.GetMethod(member, parameters));
        Assert.Equal(methods.Length, typeof(MigrationColumnOptions<MigrationCreateColumnOptions, MigrationCreateColumnCascade>).GetMethods().Length);

        foreach (var method in methods)
        {
            var parameters = method.GetParameters()
                .Select(parameter => parameter.ParameterType == typeof(FluentMigrator.SystemMethods) ? typeof(MigrationSystemMethod) : parameter.ParameterType)
                .ToArray();
            var owned = typeof(MigrationColumnOptions<MigrationCreateColumnOptions, MigrationCreateColumnCascade>).GetMethod(method.Name, parameters);
            Assert.NotNull(owned);
            var expected = method.ReturnType == typeof(ICreateColumnOptionSyntax)
                ? typeof(MigrationCreateColumnOptions)
                : typeof(MigrationCreateColumnCascade);
            Assert.Equal(expected, owned.ReturnType);
        }
    }

    internal static readonly string[] CascadeInventory = ["OnDelete", "OnUpdate", "OnDeleteOrUpdate"];

    [Fact]
    public void ColumnCascade_PinnedMembers_HaveOwnedSignatures()
    {
        var native = typeof(IForeignKeyCascadeSyntax<ICreateColumnOptionSyntax, ICreateColumnOptionOrForeignKeyCascadeSyntax>);
        var methods = native.GetMethods();
        var inventory = CascadeInventory;
        Assert.Equal(methods.Length, inventory.Length);
        Assert.Distinct(inventory);
        foreach (var member in inventory)
            Assert.NotNull(native.GetMethod(member, [typeof(System.Data.Rule)]));
        Assert.Equal(methods.Length, typeof(MigrationColumnCascade<MigrationCreateColumnOptions, MigrationCreateColumnCascade>).GetMethods().Length);

        foreach (var method in methods)
        {
            var parameters = method.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
            var owned = typeof(MigrationColumnCascade<MigrationCreateColumnOptions, MigrationCreateColumnCascade>).GetMethod(method.Name, parameters);
            Assert.NotNull(owned);
            var expected = method.ReturnType == typeof(ICreateColumnOptionSyntax)
                ? typeof(MigrationCreateColumnOptions)
                : typeof(MigrationCreateColumnCascade);
            Assert.Equal(expected, owned.ReturnType);
        }
    }
}

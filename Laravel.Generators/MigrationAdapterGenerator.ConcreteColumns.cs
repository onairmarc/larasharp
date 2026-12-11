using System.Text;
using Microsoft.CodeAnalysis;

namespace Laravel.Generators;

public sealed partial class MigrationAdapterGenerator
{
    private const string TypeSyntax = "FluentMigrator.Builders.IColumnTypeSyntax`1";
    private const string OptionSyntax = "FluentMigrator.Builders.IColumnOptionSyntax`2";
    private const string CascadeSyntax = "FluentMigrator.Builders.IForeignKeyCascadeSyntax`2";

    private static readonly ColumnFamily[] ColumnFamilies =
    [
        new("CreateColumn", "Create.Column.ICreateColumn", "CreateColumn", false),
        new("AlterColumn", "Alter.Column.IAlterColumn", "AlterColumn", false),
        new("AlterTableColumn", "Alter.Table.IAlterTableColumn", "AlterTableColumn", true)
    ];

    private static void EmitConcreteColumnContracts(SourceProductionContext context, StringBuilder source, Compilation compilation,
        MigrationAdapterContract.Stage[] stages)
    {
        foreach (var family in ColumnFamilies)
        {
            var options = "Migration" + family.Owned + "Options";
            var cascade = "Migration" + family.Owned + "Cascade";
            if (!family.Table)
            {
                var symbol = compilation.GetTypeByMetadataName(family.Native("AsTypeOrInSchemaSyntax"))!;
                source.Append("public interface Migration").Append(family.Owned).Append("TypeOrSchema : MigrationColumnType<")
                    .Append(options).AppendLine("> {");
                foreach (var method in Methods(context, symbol, stages))
                    source.Append(Signature(method, stages)).AppendLine(";");
                source.AppendLine("}");
            }
            source.Append("public interface ").Append(options).Append(" : ");
            if (family.Table)
                source.Append("MigrationAlterTable, ");
            source.Append("MigrationColumnOptions<").Append(options).Append(", ").Append(cascade).AppendLine("> {");
            var optionSymbol = compilation.GetTypeByMetadataName(family.OptionNative)!;
            foreach (var method in Methods(context, optionSymbol, stages))
                source.Append(Signature(method, stages)).AppendLine(";");
            source.AppendLine("}");
            source.Append("public interface ").Append(cascade).Append(" : ").Append(options).Append(", MigrationColumnCascade<")
                .Append(options).Append(", ").Append(cascade).AppendLine("> { }");
        }

        EmitTableColumnContracts(context, source, compilation);
    }

    private static void EmitTableColumnContracts(SourceProductionContext context, StringBuilder source, Compilation compilation)
    {
        source.AppendLine("public interface MigrationCreateTableColumnType {");
        EmitConcreteSignatures(context, source, compilation, TypeSyntax);
        source.AppendLine("}");
        source.AppendLine("public interface MigrationCreateTableColumnOptions : MigrationCreateTableColumns {");
        EmitConcreteSignatures(context, source, compilation, OptionSyntax);
        source.AppendLine("}");
        source.AppendLine("public interface MigrationCreateTableColumnCascade : MigrationCreateTableColumnOptions {");
        EmitConcreteSignatures(context, source, compilation, CascadeSyntax);
        source.AppendLine("}");
    }

    private static void EmitConcreteSignatures(SourceProductionContext context, StringBuilder source, Compilation compilation, string native)
    {
        foreach (var method in ColumnMethods(context, compilation, native))
            source.Append(ColumnSignature(method, "MigrationCreateTableColumnCascade").Replace("TOptions", "MigrationCreateTableColumnOptions")).AppendLine(";");
    }

    private static void EmitConcreteColumnAdapters(SourceProductionContext context, StringBuilder source, Compilation compilation,
        MigrationAdapterContract.Stage[] stages)
    {
        foreach (var family in ColumnFamilies)
            EmitFamilyAdapters(context, source, compilation, stages, family);
        EmitTableColumnAdapters(context, source, compilation, stages);
    }

    private static void EmitFamilyAdapters(SourceProductionContext context, StringBuilder source, Compilation compilation,
        MigrationAdapterContract.Stage[] stages, ColumnFamily family)
    {
        var options = "Migration" + family.Owned + "Options";
        var cascade = "Migration" + family.Owned + "Cascade";
        var next = "global::" + family.OptionNative;
        var nextCascade = "global::" + family.CascadeNative;
        if (!family.Table)
            EmitFamilyTypeAdapters(context, source, compilation, stages, family);

        source.Append("internal class ").Append(family.Adapter).Append("Options(").Append(next).Append(" builder) : ColumnOptions<")
            .Append(next).Append(", ").Append(nextCascade).Append(", ").Append(options).Append(", ").Append(cascade)
            .Append(">(builder, value => new ").Append(family.Adapter).Append("Options(value), value => new ")
            .Append(family.Adapter).Append("Cascade(value)), ").Append(options).AppendLine(" {");
        EmitForwardedMethods(context, source, compilation.GetTypeByMetadataName(family.OptionNative)!, stages);
        if (family.Table)
            EmitForwardedMethods(context, source, compilation.GetTypeByMetadataName(
                "FluentMigrator.Builders.Alter.Table.IAlterTableAddColumnOrAlterColumnSyntax")!, stages);
        source.AppendLine("}");
        EmitCascadeAdapter(context, source, compilation, family.Adapter, nextCascade);
    }

    private static void EmitFamilyTypeAdapters(SourceProductionContext context, StringBuilder source, Compilation compilation,
        MigrationAdapterContract.Stage[] stages, ColumnFamily family)
    {
        var options = "Migration" + family.Owned + "Options";
        var next = "global::" + family.OptionNative;
        var baseType = "ColumnType<" + next + ", " + options + ">";
        var wrap = "(builder, value => new " + family.Adapter + "Options(value))";
        source.Append("internal sealed class ").Append(family.Adapter).Append("BareType(global::").Append(family.Native("AsTypeSyntax"))
            .Append(" builder) : ").Append(baseType).Append(wrap).AppendLine(" { }");
        source.Append("internal sealed class ").Append(family.Adapter).Append("Type(global::").Append(family.Native("AsTypeOrInSchemaSyntax"))
            .Append(" builder) : ").Append(baseType).Append(wrap).Append(", Migration").Append(family.Owned).AppendLine("TypeOrSchema {");
        EmitForwardedMethods(context, source, compilation.GetTypeByMetadataName(family.Native("AsTypeOrInSchemaSyntax"))!, stages);
        source.AppendLine("}");
    }

    private static void EmitCascadeAdapter(SourceProductionContext context, StringBuilder source, Compilation compilation, string adapter, string native)
    {
        var options = "Migration" + adapter + "Options";
        var cascade = "Migration" + adapter + "Cascade";
        source.Append("internal sealed class ").Append(adapter).Append("Cascade(").Append(native).Append(" builder) : ")
            .Append(adapter).Append("Options(builder), ").Append(cascade).AppendLine(" {");
        foreach (var method in ColumnMethods(context, compilation, CascadeSyntax))
        {
            var result = method.ReturnType.Name == "TNextFk" ? adapter + "Cascade" : adapter + "Options";
            source.Append("public ").Append(ColumnSignature(method, cascade).Replace("TOptions", options)).Append(" => new ")
                .Append(result).Append("(builder.").Append(method.Name).Append('(')
                .Append(string.Join(", ", method.Parameters.Select(parameter => parameter.Name))).AppendLine("));");
        }
        source.AppendLine("}");
    }

    private static void EmitTableColumnAdapters(SourceProductionContext context, StringBuilder source, Compilation compilation,
        MigrationAdapterContract.Stage[] stages)
    {
        const string native = "global::FluentMigrator.Builders.Create.Table.";
        source.AppendLine("internal sealed class CreateTableColumnType(" + native + "ICreateTableColumnAsTypeSyntax builder) : ColumnType<" +
            native + "ICreateTableColumnOptionOrWithColumnSyntax, MigrationCreateTableColumnOptions>(builder, value => new CreateTableColumnOptions(value)), MigrationCreateTableColumnType { }");
        source.AppendLine("internal class CreateTableColumnOptions(" + native + "ICreateTableColumnOptionOrWithColumnSyntax builder) : ColumnOptions<" +
            native + "ICreateTableColumnOptionOrWithColumnSyntax, " + native + "ICreateTableColumnOptionOrForeignKeyCascadeOrWithColumnSyntax, " +
            "MigrationCreateTableColumnOptions, MigrationCreateTableColumnCascade>(builder, value => new CreateTableColumnOptions(value), " +
            "value => new CreateTableColumnCascade(value)), MigrationCreateTableColumnOptions {");
        EmitForwardedMethods(context, source, compilation.GetTypeByMetadataName(
            "FluentMigrator.Builders.Create.Table.ICreateTableWithColumnSyntax")!, stages);
        source.AppendLine("}");
        EmitCascadeAdapter(context, source, compilation, "CreateTableColumn",
            native + "ICreateTableColumnOptionOrForeignKeyCascadeOrWithColumnSyntax");
    }

    private static void EmitForwardedMethods(SourceProductionContext context, StringBuilder source, INamedTypeSymbol symbol,
        MigrationAdapterContract.Stage[] stages)
    {
        foreach (var method in Methods(context, symbol, stages))
        {
            var target = FindStage(stages, method.ReturnType);
            source.Append("public ").Append(Signature(method, stages)).Append(" => ");
            if (target is not null)
                source.Append("new ").Append(target.Adapter).Append('(');
            source.Append("builder.").Append(method.Name).Append('(')
                .Append(string.Join(", ", method.Parameters.Select(parameter => parameter.Name))).Append(')');
            if (target is not null)
                source.Append(')');
            source.AppendLine(";");
        }
    }

    private sealed class ColumnFamily(string owned, string native, string adapter, bool table)
    {
        internal string Owned { get; } = owned;
        internal string Adapter { get; } = adapter;
        internal bool Table { get; } = table;
        internal string OptionNative => Native(Table ? "OptionOrAddColumnOrAlterColumnSyntax" : "OptionSyntax");
        internal string CascadeNative => Native(Table ? "OptionOrAddColumnOrAlterColumnOrForeignKeyCascadeSyntax" : "OptionOrForeignKeyCascadeSyntax");
        internal string Native(string suffix) => "FluentMigrator.Builders." + native + suffix;
    }
}

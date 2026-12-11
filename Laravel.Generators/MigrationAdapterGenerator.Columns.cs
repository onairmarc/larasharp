using System.Text;
using Microsoft.CodeAnalysis;

namespace Laravel.Generators;

public sealed partial class MigrationAdapterGenerator
{
    private static IEnumerable<IMethodSymbol> ColumnMethods(SourceProductionContext context, Compilation compilation, string name)
    {
        foreach (var method in compilation.GetTypeByMetadataName(name)!.GetMembers().OfType<IMethodSymbol>()
            .Where(method => method.MethodKind == MethodKind.Ordinary)
            .OrderBy(method => method.ToDisplayString(), StringComparer.Ordinal))
        {
            if (CanGenerateColumnMethod(method))
                yield return method;
            else
                context.ReportDiagnostic(Diagnostic.Create(UnsupportedMember, Location.None, method.ToDisplayString()));
        }
    }

    private static bool CanGenerateColumnMethod(IMethodSymbol method) =>
        method.Arity == 0 && method.ReturnType is ITypeParameterSymbol parameter &&
        (parameter.Name == "TNext" || parameter.Name == "TNextFk") &&
        method.Parameters.All(CanGenerateColumnParameter);

    private static bool CanGenerateColumnParameter(IParameterSymbol parameter)
    {
        if (parameter.RefKind != RefKind.None || parameter.IsParams)
            return false;
        if (parameter.IsOptional && parameter.Type.SpecialType != SpecialType.System_Boolean)
            return false;
        return IsColumnParameter(parameter.Type);
    }

    private static bool IsColumnParameter(ITypeSymbol type) =>
        type.SpecialType is SpecialType.System_String or SpecialType.System_Object or SpecialType.System_Int32 or SpecialType.System_Boolean ||
        type.ToDisplayString() is "FluentMigrator.Model.IColumnDataType" or "FluentMigrator.SystemMethods" or "System.Data.Rule" or
            "System.Collections.Generic.Dictionary<string, string>";

    private static void EmitColumnContracts(SourceProductionContext context, StringBuilder source, Compilation compilation)
    {
        EmitColumnContract(context, source, compilation, "FluentMigrator.Builders.IColumnTypeSyntax`1", "MigrationColumnType<TOptions>");
        EmitColumnContract(context, source, compilation, "FluentMigrator.Builders.IColumnOptionSyntax`2", "MigrationColumnOptions<TOptions, TCascade>");
        EmitColumnContract(context, source, compilation, "FluentMigrator.Builders.IForeignKeyCascadeSyntax`2",
            "MigrationColumnCascade<TOptions, TCascade> : MigrationColumnOptions<TOptions, TCascade>");
    }

    private static void EmitColumnContract(SourceProductionContext context, StringBuilder source, Compilation compilation, string native, string owned)
    {
        source.Append("public interface ").Append(owned).AppendLine(" {");
        foreach (var method in ColumnMethods(context, compilation, native))
            source.Append(ColumnSignature(method, "TCascade")).AppendLine(";");
        source.AppendLine("}");
    }

    private static void EmitColumnAdapters(SourceProductionContext context, StringBuilder source, Compilation compilation)
    {
        source.AppendLine("internal class ColumnType<TNext, TOptions>(global::FluentMigrator.Builders.IColumnTypeSyntax<TNext> builder, global::System.Func<TNext, TOptions> wrap) : MigrationColumnType<TOptions> where TNext : global::FluentMigrator.Infrastructure.IFluentSyntax {");
        EmitColumnMethods(context, source, compilation, "FluentMigrator.Builders.IColumnTypeSyntax`1");
        source.AppendLine("}");
        source.AppendLine("internal class ColumnOptions<TNext, TCascade, TOptions, TOwnedCascade>(global::FluentMigrator.Builders.IColumnOptionSyntax<TNext, TCascade> builder, global::System.Func<TNext, TOptions> wrap, global::System.Func<TCascade, TOwnedCascade> wrapCascade) : MigrationColumnOptions<TOptions, TOwnedCascade> where TNext : global::FluentMigrator.Infrastructure.IFluentSyntax, global::FluentMigrator.Builders.IColumnOptionSyntax<TNext, TCascade> where TCascade : global::FluentMigrator.Infrastructure.IFluentSyntax, global::FluentMigrator.Builders.IColumnOptionSyntax<TNext, TCascade>, global::FluentMigrator.Builders.IForeignKeyCascadeSyntax<TNext, TCascade> {");
        EmitColumnMethods(context, source, compilation, "FluentMigrator.Builders.IColumnOptionSyntax`2");
        source.AppendLine("}");
        source.AppendLine("internal sealed class AlterTableColumnType(global::FluentMigrator.Builders.Alter.Table.IAlterTableColumnAsTypeSyntax builder) : ColumnType<global::FluentMigrator.Builders.Alter.Table.IAlterTableColumnOptionOrAddColumnOrAlterColumnSyntax, MigrationAlterTableColumnOptions>(builder, value => new AlterTableColumnOptions(value));");
    }

    private static void EmitColumnMethods(SourceProductionContext context, StringBuilder source, Compilation compilation, string native)
    {
        foreach (var method in ColumnMethods(context, compilation, native))
        {
            var wrap = method.ReturnType.Name == "TNextFk" ? "wrapCascade" : "wrap";
            var arguments = method.Parameters.Select(ColumnArgument);
            source.Append("public ").Append(ColumnSignature(method, "TOwnedCascade")).Append(" => ")
                .Append(wrap).Append("(builder.").Append(method.Name).Append('(')
                .Append(string.Join(", ", arguments)).AppendLine("));");
        }
    }

    private static string ColumnSignature(IMethodSymbol method, string cascade)
    {
        var result = method.ReturnType.Name == "TNextFk" ? cascade : "TOptions";
        var parameters = method.Parameters.Select(parameter =>
            ColumnParameterType(parameter.Type) + " " + parameter.Name +
            (parameter.IsOptional ? " = " + (parameter.ExplicitDefaultValue is bool value && value ? "true" : "false") : ""));
        return result + " " + method.Name + "(" + string.Join(", ", parameters) + ")";
    }

    private static string ColumnParameterType(ITypeSymbol type) => type.ToDisplayString() switch
    {
        "FluentMigrator.Model.IColumnDataType" => "MigrationColumnDataType",
        "FluentMigrator.SystemMethods" => "MigrationSystemMethod",
        _ => TypeName(type)
    };

    private static string ColumnArgument(IParameterSymbol parameter) => parameter.Type.ToDisplayString() switch
    {
        "FluentMigrator.Model.IColumnDataType" => "new ColumnDataTypeAdapter(" + parameter.Name + ")",
        "FluentMigrator.SystemMethods" => "(global::FluentMigrator.SystemMethods)" + parameter.Name,
        _ => parameter.Name
    };
}

using System.Text;
using Microsoft.CodeAnalysis;

namespace Laravel.Generators;

public sealed partial class MigrationAdapterGenerator
{
    private static IEnumerable<IPropertySymbol> Properties(INamedTypeSymbol symbol, MigrationAdapterContract.Stage[] stages) =>
        symbol.GetMembers().OfType<IPropertySymbol>()
            .Where(CanGenerateProperty)
            .OrderBy(property => property.ToDisplayString(), StringComparer.Ordinal);

    internal static bool CanGenerateProperty(IPropertySymbol property)
    {
        if (property.IsIndexer)
            return false;
        if (SupportedType(property.Type))
            return true;
        return property.SetMethod is null && (IsIndexColumn(property.Type) ||
            FindStage(MigrationAdapterContract.Stages, property.Type) is not null);
    }

    private static bool IsIndexColumn(ITypeSymbol type) =>
        type.ToDisplayString() == "FluentMigrator.Model.IndexColumnDefinition";

    private static string PropertyType(IPropertySymbol property, MigrationAdapterContract.Stage[] stages) =>
        IsIndexColumn(property.Type) ? "MigrationIndexColumn" : FindStage(stages, property.Type)?.Owned ?? TypeName(property.Type);

    private static string PropertySignature(IPropertySymbol property, MigrationAdapterContract.Stage[] stages) =>
        PropertyType(property, stages) + " " + property.Name + " { " +
        (property.GetMethod is null ? "" : "get; ") + (property.SetMethod is null ? "" : "set; ") + "}";

    private static void EmitProperty(StringBuilder source, IPropertySymbol property, MigrationAdapterContract.Stage[] stages)
    {
        var target = FindStage(stages, property.Type);
        source.Append("public ").Append(PropertyType(property, stages)).Append(' ').Append(property.Name).Append(" { ");
        if (property.GetMethod is not null)
        {
            source.Append("get => ");
            if (IsIndexColumn(property.Type))
                source.Append("new IndexColumn(");
            else if (target is not null)
                source.Append("new ").Append(target.Adapter).Append("(");
            source.Append("builder.").Append(property.Name);
            if (target?.Owned == "MigrationExecute")
                source.Append(", assembly");
            if (IsIndexColumn(property.Type) || target is not null)
                source.Append(')');
            source.Append("; ");
        }
        if (property.SetMethod is not null)
            source.Append("set => builder.").Append(property.Name).Append(" = value; ");
        source.AppendLine("}");
    }
}

using Microsoft.CodeAnalysis;

namespace Laravel.Generators;

internal static class MigrationAdapterBaseline
{
    private static readonly DiagnosticDescriptor MissingMember = new(
        "LARAVEL102",
        "Incompatible migration member",
        "Pinned migration member '{0}.{1}' is missing or incompatible",
        "Laravel",
        DiagnosticSeverity.Error,
        true);

    internal static readonly DiagnosticDescriptor MissingRoot = new(
        "LARAVEL100",
        "Missing migration stage",
        "Migration stage '{0}' is missing",
        "Laravel",
        DiagnosticSeverity.Error,
        true);

    internal static bool ValidateInactive(SourceProductionContext context, Compilation compilation)
    {
        var valid = true;
        foreach (var name in MigrationAdapterContract.InactiveRoots)
        {
            if (compilation.GetTypeByMetadataName(name) is not null)
                continue;
            context.ReportDiagnostic(Diagnostic.Create(MissingRoot, Location.None, name));
            valid = false;
        }
        foreach (var (stage, signature) in MigrationAdapterContract.InactiveBaseline)
        {
            var symbol = compilation.GetTypeByMetadataName(stage);
            if (symbol is not null && symbol.GetMembers().SelectMany(MemberMethods).Any(method => BaselineSignature(method) == signature))
                continue;
            context.ReportDiagnostic(Diagnostic.Create(MissingMember, Location.None, stage, signature));
            valid = false;
        }
        return valid;
    }

    internal static bool Validate(SourceProductionContext context, MigrationAdapterContract.Stage[] stages, INamedTypeSymbol?[] symbols)
    {
        var valid = ValidateParents(context, stages, symbols);
        foreach (var (stage, signature) in MigrationAdapterContract.ActiveBaseline)
        {
            var index = Array.FindIndex(stages, item => item.Owned == stage);
            if (index >= 0 && symbols[index]!.GetMembers().OfType<IMethodSymbol>().Any(method => BaselineSignature(method) == signature))
                continue;
            context.ReportDiagnostic(Diagnostic.Create(MissingMember, Location.None, stage, signature));
            valid = false;
        }
        foreach (var (native, signature) in MigrationAdapterContract.InactiveBaseline)
        {
            var index = Array.FindIndex(stages, stage => stage.Native == native);
            if (index < 0)
                continue;
            var method = symbols[index]!.GetMembers().SelectMany(MemberMethods)
                .FirstOrDefault(item => BaselineSignature(item) == signature);
            if (method is not null && (method.AssociatedSymbol is IPropertySymbol property
                    ? MigrationAdapterGenerator.CanGenerateProperty(property)
                    : MigrationAdapterGenerator.CanGenerate(symbols[index]!, method, stages)))
                continue;
            context.ReportDiagnostic(Diagnostic.Create(MissingMember, Location.None, native, signature));
            valid = false;
        }
        return valid;
    }

    private static bool ValidateParents(SourceProductionContext context, MigrationAdapterContract.Stage[] stages, INamedTypeSymbol?[] symbols)
    {
        var valid = true;
        for (var i = 0; i < stages.Length; i++)
        {
            foreach (var parent in new[] { stages[i].Parent, stages[i].AdditionalParent }.OfType<string>())
            {
                var parentIndex = Array.FindIndex(stages, stage => stage.Owned == parent);
                if (parentIndex >= 0 && symbols[i]!.AllInterfaces.Any(item => SymbolEqualityComparer.Default.Equals(item, symbols[parentIndex])))
                    continue;
                context.ReportDiagnostic(Diagnostic.Create(MissingMember, Location.None, stages[i].Native, "inherited stage " + parent));
                valid = false;
            }
        }
        return valid;
    }

    private static IEnumerable<IMethodSymbol> MemberMethods(ISymbol member) => member switch
    {
        IMethodSymbol method => [method],
        IPropertySymbol property => new[] { property.GetMethod, property.SetMethod }.OfType<IMethodSymbol>(),
        _ => []
    };

    private static string BaselineSignature(IMethodSymbol method)
    {
        if (method.MethodKind is not (MethodKind.Ordinary or MethodKind.PropertyGet or MethodKind.PropertySet) || method.Arity != 0)
            return "";
        var parameters = method.Parameters.Select(parameter =>
            (parameter.IsParams ? "params " : "") +
            (parameter.RefKind == RefKind.None ? "" : parameter.RefKind.ToString().ToLowerInvariant() + " ") +
            parameter.Type.ToDisplayString() + (parameter.IsOptional ? " = " + DefaultValue(parameter) : ""));
        return method.Name + "(" + string.Join(",", parameters) + ")->" + method.ReturnType.ToDisplayString();
    }

    private static string DefaultValue(IParameterSymbol parameter) => parameter.ExplicitDefaultValue switch
    {
        null => "null",
        bool value => value ? "true" : "false",
        object value => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? ""
    };
}

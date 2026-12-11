using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Laravel.Generators;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MigrationDeclarationAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Invalid = new(
        "LARAVEL003", "Invalid migration identity", "Migration declaration has an invalid {0}", "Laravel", DiagnosticSeverity.Error, true);

    private static readonly DiagnosticDescriptor Duplicate = new(
        "LARAVEL004", "Duplicate published migration", "Published migration '{0}' is replaced more than once",
        "Laravel", DiagnosticSeverity.Error, true, customTags: WellKnownDiagnosticTags.CompilationEnd);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Invalid, Duplicate);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var published = new ConcurrentBag<(INamedTypeSymbol Symbol, string Target)>();
            start.RegisterSymbolAction(symbolContext => AnalyzeSymbol(symbolContext, published), SymbolKind.NamedType);
            start.RegisterCompilationEndAction(end =>
            {
                foreach (var group in published.GroupBy(item => item.Target).Where(group => group.Count() > 1))
                {
                    foreach (var item in group)
                        end.ReportDiagnostic(Diagnostic.Create(Duplicate, item.Symbol.Locations.FirstOrDefault(), item.Target));
                }
            });
        });
    }

    private static void AnalyzeSymbol(SymbolAnalysisContext context, ConcurrentBag<(INamedTypeSymbol Symbol, string Target)> published)
    {
        var symbol = (INamedTypeSymbol)context.Symbol;
        var attributes = symbol.GetAttributes();
        var version = attributes.FirstOrDefault(attribute => IsVersion(attribute.AttributeClass));
        var publication = attributes.FirstOrDefault(attribute => IsPublished(attribute.AttributeClass));
        var versionType = version?.AttributeClass?.ToDisplayString();
        var knownVersion = versionType is "Laravel.Database.MigrationVersionAttribute" or "Laravel.Database.TimestampedMigrationAttribute";
        var id = knownVersion ? version!.ConstructorArguments.LastOrDefault().Value as string : null;
        if (knownVersion && !ValidId(id))
            context.ReportDiagnostic(Diagnostic.Create(Invalid, symbol.Locations.FirstOrDefault(), "migration ID"));
        if (IsMigration(symbol) && symbol.DeclaredAccessibility != Accessibility.Public)
            context.ReportDiagnostic(Diagnostic.Create(Invalid, symbol.Locations.FirstOrDefault(), "visibility"));
        if (publication is null)
            return;

        var target = publication.AttributeClass?.TypeArguments.FirstOrDefault() as INamedTypeSymbol;
        if (version is null || !IsMigration(symbol) || target is null || !IsMigration(target))
        {
            context.ReportDiagnostic(Diagnostic.Create(Invalid, symbol.Locations.FirstOrDefault(), "published attribute"));
            return;
        }

        published.Add((symbol, target.ToDisplayString()));
    }

    private static bool IsPublished(INamedTypeSymbol? type) =>
        type?.OriginalDefinition.ToDisplayString() == "Laravel.Database.PublishedMigrationAttribute<TPackageMigration>";

    private static bool IsVersion(INamedTypeSymbol? type)
    {
        while (type is not null)
        {
            if (type.ToDisplayString() == "Laravel.Database.MigrationVersionAttribute")
                return true;

            type = type.BaseType;
        }

        return false;
    }

    private static bool IsMigration(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() == "Laravel.Database.Migration")
                return true;
        }

        return false;
    }

    private static bool ValidId(string? value) =>
        value is { Length: > 0 and <= 200 } &&
        value.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_' or '.');
}
